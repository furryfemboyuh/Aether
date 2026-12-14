using System;
using System.Collections.Generic;
using System.Linq;
using Aether.Client.Game;
using Aether.Client.VR;
using Aether.Runtime;
using Aether.Runtime.Logging;
using Aether.Runtime.Modules;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Aether.Client.UI
{
    /// <summary>
    /// The AETHER menu: a world-space panel with a category rail, a searchable module list
    /// and a detail pane for the selected module or for profiles. It owns its own hit-testing
    /// (see <see cref="Hitbox"/>) and is driven once per frame by <see cref="Tick"/>.
    /// </summary>
    public sealed class MenuController
    {
        private const float W = 960f, H = 600f;
        private const float HeaderH = 72f, Pad = 16f;
        private const float RailW = 176f, ListX = 204f, ListW = 420f, DetailX = 636f, DetailW = 308f;
        private const float BodyY = 72f, BodyH = 512f;
        private const float MetresPerUnit = 0.0005f;

        private const string FilterAll = "All", FilterFavorites = "Favorites", FilterRecent = "Recent";
        private static readonly Color StarOn = new Color(1f, 0.78f, 0.28f);

        private readonly AetherRuntime _runtime;
        private readonly IGameAdapter _game;
        private readonly GameObject _root;
        private readonly RectTransform _canvas;
        private readonly CanvasGroup _group;
        private readonly MenuAnchor _anchor = new MenuAnchor();
        private readonly VrPointer _vrPointer = new VrPointer();
        private readonly DesktopPointer _desktopPointer = new DesktopPointer();
        private readonly List<Hitbox> _hitboxes = new List<Hitbox>();
        private readonly Dictionary<Module, Action<bool>> _switches = new Dictionary<Module, Action<bool>>();
        private readonly GameObject _beam;
        private readonly MenuOverlay _overlay = new MenuOverlay();
        private bool _overlayWasActive;

        private RectTransform? _listViewport, _listContent, _detailViewport, _detailContent;
        private Image? _cursor;
        private float _listScroll, _listMax, _detailScroll, _detailMax;

        private string _filter = FilterAll;
        private string _search = "";
        private bool _searchFocused;
        private Module? _selected;
        private bool _showProfiles;
        private Module? _capturingKey;
        private string? _confirmDelete;

        private bool _open;
        private float _openT;
        private readonly MenuButton _button = new MenuButton();
        private bool _needsBuild = true;
        private bool _needsList, _needsDetail;
        private Hitbox? _hover, _captured;
        private bool _wasPressed;
        private bool _textHooked;

        public bool IsOpen => _open;
        /// <summary>True while the search box is taking keyboard input.</summary>
        public bool IsTyping => _open && _searchFocused;

        public MenuController(AetherRuntime runtime, IGameAdapter game)
        {
            _runtime = runtime;
            _game = game;

            _root = new GameObject("AetherMenu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            UnityEngine.Object.DontDestroyOnLoad(_root);
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 6000;
            _canvas = (RectTransform)_root.transform;
            _canvas.sizeDelta = new Vector2(W, H);
            _group = _root.GetComponent<CanvasGroup>();
            _root.SetActive(false);

            // The pointer beam is its own tiny canvas so it draws with the same always-available UI shader.
            _beam = new GameObject("AetherBeam", typeof(RectTransform), typeof(Canvas));
            UnityEngine.Object.DontDestroyOnLoad(_beam);
            _beam.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var beamRect = (RectTransform)_beam.transform;
            beamRect.sizeDelta = new Vector2(1f, 1f);
            beamRect.pivot = new Vector2(0.5f, 0f);
            var beamImage = _beam.AddComponent<Image>();
            beamImage.raycastTarget = false;
            OnTop.Apply(_beam);
            _beam.SetActive(false);

            Theme.Changed += OnThemeChanged;
            runtime.Modules.StateChanged += OnModuleState;
            runtime.Events.Subscribe<Aether.Runtime.Events.ProfileApplied>(_ => { _needsBuild = true; });
        }

        public void Dispose()
        {
            Theme.Changed -= OnThemeChanged;
            _runtime.Modules.StateChanged -= OnModuleState;
            UnhookText();
            _overlay.Dispose();
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_beam != null) UnityEngine.Object.Destroy(_beam);
        }

        private void OnThemeChanged() => _needsBuild = true;

        private void OnModuleState(Module module)
        {
            if (_switches.TryGetValue(module, out var set)) set(module.Enabled);
            if (_filter == FilterRecent) _needsList = true;
            if (module == _selected) _needsDetail = true;
        }

        public void Open()
        {
            if (_open) return;
            _open = true;
            _anchor.Reset();
            _needsBuild = true;
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            _searchFocused = false;
            _capturingKey = null;
            _confirmDelete = null;
        }

        public void Toggle() { if (_open) Close(); else Open(); }

        /// <summary>Shows a module's detail pane.</summary>
        public void Select(Module? module) { _selected = module; _showProfiles = false; _detailScroll = 0f; _needsBuild = true; }

        /// <summary>Shows the profiles pane.</summary>
        public void ShowProfiles(bool show = true) { _showProfiles = show; _detailScroll = 0f; _needsBuild = true; }

        /// <summary>Filters the list: "All", "Favorites", "Recent" or a category name.</summary>
        public void SetFilter(string filter) { _filter = filter; _listScroll = 0f; _needsBuild = true; }

        /// <summary>Sets the search text; <paramref name="focus"/> also shows the caret and, in VR, the keyboard.</summary>
        public void SetSearch(string text, bool focus = false) { _search = text ?? ""; _searchFocused = focus; _listScroll = 0f; _needsBuild = true; }

        // ---- frame ------------------------------------------------------------------------

        public void Tick(float dt)
        {
            ReadToggle(XrInput.Active, dt);
            // Opened from the keyboard, the menu lives on the monitor (the third-person camera while a
            // headset is on) and takes the mouse; opened from a controller it lives in the headset.
            var vr = XrInput.Active && !_openedFromKeyboard;
            var flatCamera = vr ? null : FlatCamera();

            var target = _open ? 1f : 0f;
            _openT = Theme.Animations ? Mathf.MoveTowards(_openT, target, dt / 0.18f) : target;
            if (_openT <= 0f)
            {
                if (_root.activeSelf) { _root.SetActive(false); _beam.SetActive(false); UnhookText(); }
                _overlay.Hide();
                return;
            }

            var eased = 1f - Mathf.Pow(1f - _openT, 3f);
            var scale = MetresPerUnit * Mathf.Clamp(MenuPrefs.Scale, 0.5f, 2f);
            if (!vr)
            {
                // On a flat screen a VR-sized panel is tiny; size it to the window instead.
                var camera = flatCamera;
                if (camera != null)
                {
                    var distance = Mathf.Max(0.45f, MenuPrefs.Distance);
                    var viewHeight = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                    var fit = Mathf.Min(0.74f * viewHeight / H, 0.92f * viewHeight * camera.aspect / W);
                    scale = fit * Mathf.Clamp(MenuPrefs.Scale, 0.5f, 1.3f);
                }
            }
            if (!_anchor.TryGetPose(_game, vr, H * scale / 2f, dt, out var position, out var rotation, flatCamera != null ? flatCamera.transform : null)) return;
            if (!_root.activeSelf) _root.SetActive(true);
            _canvas.SetPositionAndRotation(position, rotation);
            _canvas.localScale = Vector3.one * (scale * Mathf.Lerp(0.86f, 1f, eased));
            _group.alpha = eased;

            var built = false;
            if (_needsBuild && !_wasPressed) { Build(); built = true; }
            if (_needsList && !_wasPressed) { BuildList(); built = true; }
            if (_needsDetail && !_wasPressed) { BuildDetail(); built = true; }
            // Draw over walls and the world, so the menu never disappears behind something: the overlay camera draws
            // it after the game's camera has finished, and the on-top materials cover the case where it cannot.
            _overlay.Follow(vr ? HeadCamera() : flatCamera);
            if (built) OnTop.Apply(_root);
            if (built || _overlay.Active != _overlayWasActive)
            {
                _overlay.Claim(_root);
                _overlay.Claim(_beam);
                _overlayWasActive = _overlay.Active;
            }

            if (!_open) { _beam.SetActive(false); return; }
            HookText();
            CaptureKey();
            ReadPointer(vr, dt, flatCamera);
        }

        private void ReadToggle(bool vr, float dt)
        {
            if (vr)
            {
                bool held;
                switch (MenuPrefs.OpenButton)
                {
                    case MenuPrefs.OpenRightSecondary: held = XrInput.Secondary(false); break;
                    case MenuPrefs.OpenLeftPrimary: held = XrInput.Primary(true); break;
                    default: held = XrInput.Secondary(true); break;
                }
                var action = _button.Update(held, MenuPrefs.HoldToOpen);
                var leftButton = MenuPrefs.OpenButton != MenuPrefs.OpenRightSecondary;
                switch (action)
                {
                    case MenuButtonAction.Toggle:
                        SwitchOrToggle(false);
                        XrInput.Tick(leftButton, 0.4f, 0.04f);
                        break;
                    case MenuButtonAction.Open:
                        // Open it, or bring it over from the keyboard side.
                        if (!_open || _openedFromKeyboard) { SwitchOrToggle(false); XrInput.Tick(leftButton, 0.4f, 0.04f); }
                        break;
                    case MenuButtonAction.Close:
                        if (_open && !_openedFromKeyboard) Close();
                        break;
                }
            }
            if (_capturingKey == null && Keys.WasPressed(MenuPrefs.DesktopKey)) SwitchOrToggle(true);
        }

        private bool _openedFromKeyboard;
        private bool _maskChecked;

        /// <summary>Opens the menu on the side that asked for it. If it is already open on the other side it moves there instead of closing.</summary>
        private void SwitchOrToggle(bool keyboard)
        {
            if (_open && _openedFromKeyboard != keyboard)
            {
                _openedFromKeyboard = keyboard;
                _anchor.Reset();
                _beam.SetActive(false);
                _needsBuild = true; // the on-screen keyboard only belongs to the headset side
                return;
            }
            _openedFromKeyboard = keyboard;
            Toggle();
        }

        /// <summary>The camera that draws the flat screen: the game's third-person camera when it has one, otherwise the head camera.</summary>
        private Camera? HeadCamera()
        {
            var head = _game.Head;
            return head != null ? head.GetComponent<Camera>() : null;
        }

        private Camera? FlatCamera()
        {
            var camera = _game.DesktopCamera;
            if (camera != null)
            {
                if (!_maskChecked)
                {
                    _maskChecked = true;
                    if ((camera.cullingMask & (1 << _root.layer)) == 0)
                        Log.Warn("Menu", $"The third-person camera does not draw layer {_root.layer}, so the menu may not show on the monitor.");
                }
                return camera;
            }
            var head = _game.Head;
            return head != null ? head.GetComponent<Camera>() : null;
        }

        private void ReadPointer(bool vr, float dt, Camera? flatCamera)
        {
            // The visible face of a canvas looks down -Z, so the user's side of the plane is -forward.
            var plane = new Plane(-_canvas.forward, _canvas.position);
            var state = vr ? _vrPointer.Read(_game, plane, dt) : _desktopPointer.Read(_game, plane, flatCamera);

            Hitbox? top = null;
            if (state.Valid)
            {
                _root.GetComponentsInChildren(false, _hitboxes);
                // Depth-first order is draw order, so the last match is the one on top.
                for (var i = _hitboxes.Count - 1; i >= 0; i--)
                {
                    var hit = _hitboxes[i];
                    if (!Contains(hit.Rect, state.World)) continue;
                    if (hit.Clip != null && !Contains(hit.Clip, state.World)) continue;
                    top = hit;
                    break;
                }
            }

            if (top != _hover)
            {
                if (_hover != null) { var was = _hover; Safe(() => was.Hover?.Invoke(false), "hover"); }
                _hover = top;
                if (_hover != null) { var now = _hover; Safe(() => now.Hover?.Invoke(true), "hover"); }
            }

            // Recorded before any handler runs: a handler that throws must not be called again on
            // every frame the button stays down.
            var pressedBefore = _wasPressed;
            _wasPressed = state.Valid && state.Pressed;

            if (state.Valid && state.Pressed && !pressedBefore)
            {
                _captured = top;
                if (top != null)
                {
                    if (vr) XrInput.Tick(MenuPrefs.PointerIsLeft);
                    var at = Across(top.Rect, state.World);
                    if (top.Drag != null) Safe(() => top.Drag(at), "drag");
                    else Safe(() => top.Click?.Invoke(), "click");
                }
                else if (_searchFocused) { _searchFocused = false; _needsBuild = true; }
            }
            else if (state.Valid && state.Pressed && _captured != null && _captured.Drag != null)
            {
                var captured = _captured;
                var at = Across(captured.Rect, state.World);
                if (!Safe(() => captured.Drag!(at), "drag")) _captured = null; // a control that fails once is let go
            }
            if (!state.Pressed) _captured = null;

            if (state.Valid && Mathf.Abs(state.Scroll) > 0.001f)
            {
                if (_listViewport != null && Contains(_listViewport, state.World)) ScrollList(-state.Scroll);
                else if (_detailViewport != null && Contains(_detailViewport, state.World)) ScrollDetail(-state.Scroll);
            }

            if (_cursor != null)
            {
                _cursor.gameObject.SetActive(state.Valid);
                if (state.Valid)
                {
                    var local = _canvas.InverseTransformPoint(state.World);
                    _cursor.rectTransform.anchoredPosition = new Vector2(local.x + W / 2f - 6f, local.y - H / 2f + 6f);
                    _cursor.color = state.Pressed ? Theme.Accent : Color.white;
                    _cursor.transform.SetAsLastSibling();
                }
            }

            _beam.SetActive(state.Valid && state.ShowBeam);
            if (state.Valid && state.ShowBeam) DrawBeam(state);
        }

        /// <summary>Runs a control's handler. A failure is logged and the menu carries on; it never reaches the frame loop.</summary>
        private static bool Safe(Action handler, string what)
        {
            try { handler(); return true; }
            catch (Exception ex)
            {
                Log.Error("Menu", $"A menu {what} handler threw.", ex);
                return false;
            }
        }

        private void DrawBeam(PointerState state)
        {
            var along = state.World - state.Origin;
            var length = along.magnitude;
            if (length < 0.001f) { _beam.SetActive(false); return; }
            var head = _game.Head;
            var toEye = head != null ? (head.position - state.Origin).normalized : Vector3.up;
            // A quad stretched along the ray, turned to face the eye.
            var facing = Vector3.ProjectOnPlane(toEye, along.normalized);
            if (facing.sqrMagnitude < 1e-6f) facing = Vector3.up;
            var beam = (RectTransform)_beam.transform;
            beam.SetPositionAndRotation(state.Origin, Quaternion.LookRotation(-facing.normalized, along.normalized));
            beam.localScale = new Vector3(0.0025f, length, 1f);
            _beam.GetComponent<Image>().color = Theme.WithAlpha(state.Pressed ? Theme.Accent : Theme.Accent2, 0.75f);
        }

        private static bool Contains(RectTransform rect, Vector3 world)
        {
            var local = rect.InverseTransformPoint(world);
            return rect.rect.Contains(new Vector2(local.x, local.y));
        }

        private static float Across(RectTransform rect, Vector3 world)
        {
            var local = rect.InverseTransformPoint(world);
            return Mathf.InverseLerp(rect.rect.xMin, rect.rect.xMax, local.x);
        }

        private void ScrollList(float delta)
        {
            _listScroll = Mathf.Clamp(_listScroll + delta, 0f, _listMax);
            if (_listContent != null) _listContent.anchoredPosition = new Vector2(0f, _listScroll);
        }

        private void ScrollDetail(float delta)
        {
            _detailScroll = Mathf.Clamp(_detailScroll + delta, 0f, _detailMax);
            if (_detailContent != null) _detailContent.anchoredPosition = new Vector2(0f, _detailScroll);
        }

        // ---- keyboard ---------------------------------------------------------------------

        private void HookText()
        {
            if (_textHooked || Keyboard.current == null) return;
            Keyboard.current.onTextInput += OnText;
            _textHooked = true;
        }

        private void UnhookText()
        {
            if (!_textHooked) return;
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnText;
            _textHooked = false;
        }

        /// <summary>On desktop, typing while the menu is open goes straight into search.</summary>
        private void OnText(char c)
        {
            if (!_open || _capturingKey != null) return;
            if (c == '\b') { Backspace(); return; }
            if (c == '\r' || c == '\n' || c == 27) { _searchFocused = false; _needsBuild = true; return; }
            if (char.IsControl(c)) return;
            Type(c);
        }

        private void Type(char c)
        {
            if (_search.Length >= 32) return;
            _search += c;
            _searchFocused = true;
            _listScroll = 0f;
            _needsBuild = true;
        }

        private void Backspace()
        {
            if (_search.Length == 0) return;
            _search = _search.Substring(0, _search.Length - 1);
            _listScroll = 0f;
            _needsBuild = true;
        }

        private void CaptureKey()
        {
            if (_capturingKey == null || !Keys.TryAnyPressed(out var key)) return;
            var module = _capturingKey;
            _capturingKey = null;
            if (key == "Escape") { _needsDetail = true; return; }
            module.Keybind = key == "Backspace" || key == "Delete" ? "" : key;
            AetherClient.Profiles?.MarkDirty();
            _needsDetail = true;
        }

        // ---- construction -----------------------------------------------------------------

        private void Build()
        {
            _needsBuild = false;
            _hover = null; _captured = null;
            Anim.Clear();
            UiKit.Clear(_canvas);
            var p = Theme.Current;

            UiKit.Panel(_canvas, "stroke", 0, 0, W, H, Theme.WithAlpha(p.Stroke, Theme.Opacity), 22f);
            var bg = UiKit.Panel(_canvas, "background", 1.5f, 1.5f, W - 3f, H - 3f, Theme.WithAlpha(p.Background, Theme.Opacity), 21f);
            bg.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            UiKit.Icon(bg.transform, "glow", UiKit.Glow, -140, -180, 520, 420, Theme.WithAlpha(Theme.Accent, 0.16f));
            UiKit.Icon(bg.transform, "glow2", UiKit.Glow, W - 360, H - 240, 520, 420, Theme.WithAlpha(Theme.Accent2, 0.10f));
            // A panel-sized hitbox swallows clicks on empty areas so they never fall through.
            UiKit.Hit(bg, () => { if (_searchFocused) { _searchFocused = false; _needsBuild = true; } });

            BuildHeader(p);
            BuildRail(p);

            _listViewport = UiKit.Box(_canvas, "list", ListX, BodyY, ListW, BodyH);
            _listViewport.gameObject.AddComponent<RectMask2D>();
            _listContent = UiKit.Box(_listViewport, "content", 0, 0, ListW, BodyH);

            UiKit.Panel(_canvas, "detail", DetailX, BodyY, DetailW, BodyH, Theme.WithAlpha(p.Panel, 0.92f), 14f);
            _detailViewport = UiKit.Box(_canvas, "detailView", DetailX + 12f, BodyY + 12f, DetailW - 24f, BodyH - 24f);
            _detailViewport.gameObject.AddComponent<RectMask2D>();
            _detailContent = UiKit.Box(_detailViewport, "content", 0, 0, DetailW - 24f, BodyH - 24f);

            BuildList();
            BuildDetail();
            if (_searchFocused && XrInput.Active && !_openedFromKeyboard) BuildKeyboard(p);

            _cursor = UiKit.Icon(_canvas, "cursor", UiKit.Circle, 0, 0, 12, 12, Color.white);
            _cursor.gameObject.SetActive(false);
        }

        private void BuildHeader(Palette p)
        {
            UiKit.Icon(_canvas, "mark", Icons.Diamond, 26, 20, 32, 32, Theme.Accent);
            var logo = UiKit.Label(_canvas, "AETHER", 68, 16, 150, 40, 24, p.Text, TextAlignmentOptions.MidlineLeft, true);
            logo.characterSpacing = 12f;

            var field = UiKit.Panel(_canvas, "search", 220, 16, 404, 40, _searchFocused ? Color.Lerp(p.PanelHigh, Theme.Accent, 0.18f) : p.PanelHigh, 20f);
            UiKit.Icon(field.transform, "icon", Icons.Search, 14, 11, 18, 18, p.TextDim);
            var shown = _search.Length > 0 || _searchFocused ? _search + (_searchFocused ? "|" : "") : "Search modules";
            UiKit.Label(field.transform, shown, 42, 0, 320, 40, 18, _search.Length > 0 || _searchFocused ? p.Text : p.TextDim);
            UiKit.Hit(field, () => { _searchFocused = true; _needsBuild = true; });
            if (_search.Length > 0)
            {
                var clear = UiKit.Icon(field.transform, "clear", Icons.Cross, 370, 10, 20, 20, p.TextDim);
                UiKit.Hit(clear, () => { _search = ""; _listScroll = 0f; _needsBuild = true; });
            }

            var chip = UiKit.Panel(_canvas, "profile", DetailX, 16, 252, 40, _showProfiles ? Color.Lerp(p.PanelHigh, Theme.Accent, 0.22f) : p.PanelHigh, 20f);
            UiKit.Icon(chip.transform, "dot", UiKit.Circle, 16, 15, 10, 10, Theme.Accent);
            UiKit.Label(chip.transform, AetherClient.Profiles?.Active ?? "Default", 36, 0, 180, 40, 17, p.Text);
            UiKit.Icon(chip.transform, "chev", Icons.Chevron, 222, 11, 18, 18, p.TextDim);
            var chipHit = UiKit.Hit(chip, () => { _showProfiles = !_showProfiles; _confirmDelete = null; _detailScroll = 0f; _needsBuild = true; });
            chipHit.Hover = over => { if (chip != null) chip.color = over ? Color.Lerp(p.PanelHigh, Color.white, 0.1f) : (_showProfiles ? Color.Lerp(p.PanelHigh, Theme.Accent, 0.22f) : p.PanelHigh); };

            var close = UiKit.Panel(_canvas, "close", 900, 16, 44, 40, p.PanelHigh, 20f);
            UiKit.Icon(close.transform, "x", Icons.Cross, 12, 10, 20, 20, p.TextDim);
            var closeHit = UiKit.Hit(close, Close);
            closeHit.Hover = over => { if (close != null) close.color = over ? new Color(0.85f, 0.3f, 0.35f) : p.PanelHigh; };
        }

        private void BuildRail(Palette p)
        {
            var rail = UiKit.Panel(_canvas, "rail", Pad, BodyY, RailW, BodyH, Theme.WithAlpha(p.Panel, 0.92f), 14f);
            var visible = _runtime.Modules.All.Where(m => !m.Hidden).ToList();
            var y = 10f;
            RailItem(rail.transform, p, FilterAll, visible.Count, ref y);
            RailItem(rail.transform, p, FilterFavorites, visible.Count(m => m.Favorite), ref y);
            RailItem(rail.transform, p, FilterRecent, _runtime.Modules.Recent.Count, ref y);
            UiKit.Panel(rail.transform, "sep", 14, y + 5, RailW - 28, 1, p.Stroke, 0f);
            y += 12f;
            foreach (Category category in Enum.GetValues(typeof(Category)))
                RailItem(rail.transform, p, category.ToString(), visible.Count(m => m.Category == category), ref y);
            UiKit.Label(rail.transform, "v" + AetherClient.Version, 16, BodyH - 30, RailW - 32, 20, 13, Theme.WithAlpha(p.TextDim, 0.7f));
        }

        private void RailItem(Transform rail, Palette p, string name, int count, ref float y)
        {
            var selected = _filter == name;
            var row = UiKit.Panel(rail, name, 8, y, RailW - 16, 32, selected ? Theme.WithAlpha(Theme.Accent, 0.2f) : Color.clear, 9f);
            if (selected) UiKit.Panel(row.transform, "bar", 0, 6, 3, 20, Theme.Accent, 1.5f);
            UiKit.Label(row.transform, name, 14, 0, 110, 32, 16, selected ? p.Text : p.TextDim, TextAlignmentOptions.MidlineLeft, selected);
            UiKit.Label(row.transform, count.ToString(), RailW - 16 - 42, 0, 30, 32, 13, Theme.WithAlpha(p.TextDim, 0.8f), TextAlignmentOptions.MidlineRight);
            var hit = UiKit.Hit(row, () => { _filter = name; _listScroll = 0f; _showProfiles = false; _needsBuild = true; });
            hit.Hover = over => { if (row != null && !selected) row.color = over ? Theme.WithAlpha(p.PanelHigh, 0.9f) : Color.clear; };
            y += 35f; // 13 rows plus the version line fit the 512-high body
        }

        private List<Module> FilteredModules()
        {
            IEnumerable<Module> modules = _runtime.Modules.Search(_search).Where(m => !m.Hidden);
            if (_filter == FilterFavorites) modules = modules.Where(m => m.Favorite);
            else if (_filter == FilterRecent)
            {
                var hits = new HashSet<Module>(modules);
                return _runtime.Modules.Recent.Where(hits.Contains).ToList();
            }
            else if (_filter != FilterAll) modules = modules.Where(m => m.Category.ToString() == _filter);
            return modules.OrderBy(m => (int)m.Category).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void BuildList()
        {
            _needsList = false;
            if (_listContent == null || _listViewport == null) return;
            UiKit.Clear(_listContent);
            _switches.Clear();
            var p = Theme.Current;
            var modules = FilteredModules();
            var y = 0f;

            if (modules.Count == 0)
            {
                UiKit.Label(_listContent, EmptyTitle(), 30, 150, ListW - 60, 30, 20, p.Text, TextAlignmentOptions.Center, true);
                UiKit.Label(_listContent, EmptyBody(), 40, 186, ListW - 80, 120, 15, p.TextDim, TextAlignmentOptions.Top, false, true);
            }

            Category? lastCategory = null;
            var grouped = _filter == FilterAll;
            foreach (var module in modules)
            {
                if (grouped && lastCategory != module.Category)
                {
                    lastCategory = module.Category;
                    var header = UiKit.Label(_listContent, module.Category.ToString().ToUpperInvariant(), 6, y, 200, 24, 12, Theme.WithAlpha(p.TextDim, 0.85f), TextAlignmentOptions.MidlineLeft, true);
                    header.characterSpacing = 8f;
                    y += 26f;
                }
                Card(module, p, y);
                y += 74f;
            }

            _listMax = Mathf.Max(0f, y - BodyH);
            _listScroll = Mathf.Clamp(_listScroll, 0f, _listMax);
            _listContent.sizeDelta = new Vector2(ListW, Mathf.Max(BodyH, y));
            _listContent.anchoredPosition = new Vector2(0f, _listScroll);
        }

        private string EmptyTitle()
        {
            if (_search.Length > 0) return "No matches";
            if (_filter == FilterFavorites) return "No favourites yet";
            if (_filter == FilterRecent) return "Nothing used yet";
            return "Nothing here yet";
        }

        private string EmptyBody()
        {
            if (_search.Length > 0) return $"No module matches \"{_search}\".";
            if (_filter == FilterFavorites) return "Tap the star on a module to keep it here.";
            if (_filter == FilterRecent) return "Modules you switch on or off appear here.";
            return "AETHER only ships modules that are fair in multiplayer. This category is reserved for future customization that meets that bar.";
        }

        private void Card(Module module, Palette p, float y)
        {
            var isSelected = module == _selected && !_showProfiles;
            var normal = isSelected ? p.PanelHigh : Theme.WithAlpha(p.Panel, 0.92f);
            var card = UiKit.Panel(_listContent!, module.Name, 0, y, ListW, 66, normal, 12f);
            if (isSelected) UiKit.Panel(card.transform, "bar", 0, 14, 3, 38, Theme.Accent, 1.5f);
            UiKit.Label(card.transform, module.Name, 18, 9, 280, 26, 18, p.Text, TextAlignmentOptions.MidlineLeft, true);
            UiKit.Label(card.transform, module.Description, 18, 35, 290, 22, 14, p.TextDim);

            var cardHit = UiKit.Hit(card, () => { _selected = module; _showProfiles = false; _detailScroll = 0f; _needsBuild = true; }, _listViewport);
            cardHit.Hover = over => { if (card != null) card.color = over ? Color.Lerp(normal, Color.white, 0.06f) : normal; };

            var star = UiKit.Icon(card.transform, "star", Icons.Star, 318, 20, 26, 26, module.Favorite ? StarOn : Theme.WithAlpha(p.TextDim, 0.45f));
            UiKit.Hit(star, () =>
            {
                module.Favorite = !module.Favorite;
                AetherClient.Profiles?.MarkDirty();
                _needsBuild = true;
            }, _listViewport);

            if (module.IsAction)
                UiKit.Button(card.transform, "Run", 350, 18, 58, 30, () => _runtime.Modules.Activate(module), Theme.WithAlpha(Theme.Accent, 0.85f), null, 15, _listViewport);
            else
                _switches[module] = UiKit.Switch(card.transform, 358, 20, module.Enabled, () => _runtime.Modules.Toggle(module), _listViewport);
        }

        // ---- detail pane ------------------------------------------------------------------

        private void BuildDetail()
        {
            _needsDetail = false;
            if (_detailContent == null || _detailViewport == null) return;
            UiKit.Clear(_detailContent);
            var p = Theme.Current;
            var w = DetailW - 24f;
            float y;
            if (_showProfiles) y = BuildProfiles(p, w);
            else if (_selected != null) y = BuildModuleDetail(_selected, p, w);
            else
            {
                UiKit.Icon(_detailContent, "mark", Icons.Diamond, w / 2f - 28f, 140, 56, 56, Theme.WithAlpha(Theme.Accent, 0.7f));
                UiKit.Label(_detailContent, "Select a module", 0, 212, w, 28, 20, p.Text, TextAlignmentOptions.Center, true);
                UiKit.Label(_detailContent, "Its description, keybind and settings appear here.", 20, 244, w - 40, 60, 15, p.TextDim, TextAlignmentOptions.Top, false, true);
                y = 0f;
            }
            var viewH = BodyH - 24f;
            _detailMax = Mathf.Max(0f, y - viewH);
            _detailScroll = Mathf.Clamp(_detailScroll, 0f, _detailMax);
            _detailContent.sizeDelta = new Vector2(w, Mathf.Max(viewH, y));
            _detailContent.anchoredPosition = new Vector2(0f, _detailScroll);
        }

        private float BuildModuleDetail(Module module, Palette p, float w)
        {
            var c = _detailContent!;
            var clip = _detailViewport;
            var tag = module.Category.ToString();
            var tagW = 22f + tag.Length * 8.5f;
            var pill = UiKit.Panel(c, "tag", 0, 0, tagW, 24, Theme.WithAlpha(Theme.Accent, 0.2f), 12f);
            UiKit.Label(pill.transform, tag, 0, 0, tagW, 24, 13, Color.Lerp(Theme.Accent, Color.white, 0.35f), TextAlignmentOptions.Center, true);
            UiKit.Label(c, module.Name, 0, 32, w, 32, 24, p.Text, TextAlignmentOptions.MidlineLeft, true);
            UiKit.Label(c, module.Description, 0, 68, w, 62, 15, p.TextDim, TextAlignmentOptions.TopLeft, false, true);

            var y = 136f;
            if (module.IsAction)
            {
                UiKit.Label(c, "Run it", 0, y, 160, 28, 16, p.Text);
                UiKit.Button(c, "Run", w - 90, y - 1, 90, 30, () => _runtime.Modules.Activate(module), Theme.WithAlpha(Theme.Accent, 0.85f), null, 15, clip);
            }
            else
            {
                UiKit.Label(c, "Enabled", 0, y, 160, 28, 16, p.Text);
                var set = UiKit.Switch(c, w - 46, y + 1, module.Enabled, () => _runtime.Modules.Toggle(module), clip);
                // Keep the card's switch and this one in step.
                if (_switches.TryGetValue(module, out var cardSet)) _switches[module] = v => { cardSet(v); set(v); };
            }
            y += 38f;

            UiKit.Label(c, "Keybind", 0, y, 120, 30, 16, p.Text);
            var capturing = _capturingKey == module;
            var keyText = capturing ? "Press a key..." : string.IsNullOrEmpty(module.Keybind) ? "None" : module.Keybind;
            UiKit.Button(c, keyText, w - 150, y, 150, 30, () =>
            {
                if (!Keys.Available) { AetherClient.Notify("Keybind", "Keybinds need a keyboard."); return; }
                _capturingKey = capturing ? null : module;
                _needsDetail = true;
            }, capturing ? Theme.WithAlpha(Theme.Accent, 0.5f) : (Color?)null, null, 15, clip);
            y += 42f;

            UiKit.Panel(c, "divider", 0, y, w, 1, p.Stroke, 0f);
            y += 14f;

            if (module.Settings.Count == 0)
            {
                UiKit.Label(c, "This module has no settings.", 0, y, w, 24, 15, p.TextDim);
                return y + 30f;
            }
            foreach (var setting in module.Settings) y = SettingRow(setting, p, w, y, clip);
            return y + 8f;
        }

        private float SettingRow(Setting setting, Palette p, float w, float y, RectTransform? clip)
        {
            var c = _detailContent!;
            switch (setting)
            {
                case BoolSetting b:
                {
                    UiKit.Label(c, b.Label, 0, y, w - 60, 28, 16, p.Text);
                    Action<bool>? set = null;
                    set = UiKit.Switch(c, w - 46, y + 1, b.Value, () => { b.Value = !b.Value; set?.Invoke(b.Value); }, clip);
                    return y + 40f;
                }
                case FloatSetting f:
                {
                    UiKit.Label(c, f.Label, 0, y, w - 80, 24, 16, p.Text);
                    var valueLabel = UiKit.Label(c, Format(f), w - 80, y, 80, 24, 15, p.TextDim, TextAlignmentOptions.MidlineRight);
                    var range = Mathf.Max(0.0001f, f.Max - f.Min);
                    UiKit.Slider(c, 0, y + 26, w, (f.Value - f.Min) / range, t =>
                    {
                        var raw = f.Min + t * range;
                        f.Value = f.Step > 0f ? f.Min + Mathf.Round((raw - f.Min) / f.Step) * f.Step : raw;
                        if (valueLabel != null) valueLabel.text = Format(f);
                    }, clip);
                    return y + 66f;
                }
                case ChoiceSetting choice:
                {
                    UiKit.Label(c, choice.Label, 0, y, w, 24, 16, p.Text);
                    var box = UiKit.Panel(c, "choice", 0, y + 28, w, 34, p.PanelHigh, 10f);
                    var valueLabel = UiKit.Label(box.transform, choice.Value, 40, 0, w - 80, 34, 15, p.Text, TextAlignmentOptions.Center);
                    Action<int> step = dir =>
                    {
                        var n = choice.Options.Length;
                        choice.Value = choice.Options[((choice.Index + dir) % n + n) % n];
                        if (valueLabel != null) valueLabel.text = choice.Value;
                    };
                    var prev = UiKit.Icon(box.transform, "prev", Icons.Chevron, 8, 7, 20, 20, p.TextDim);
                    prev.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
                    prev.rectTransform.anchoredPosition += new Vector2(20f, 0f);
                    UiKit.Hit(UiKit.Box(box.transform, "prevHit", 0, 0, 40, 34), () => step(-1), clip);
                    UiKit.Icon(box.transform, "next", Icons.Chevron, w - 28, 7, 20, 20, p.TextDim);
                    UiKit.Hit(UiKit.Box(box.transform, "nextHit", 40, 0, w - 40, 34), () => step(1), clip);
                    return y + 74f;
                }
                case ColorSetting color:
                {
                    UiKit.Label(c, color.Label, 0, y, w - 90, 24, 16, p.Text);
                    var hexLabel = UiKit.Label(c, color.Value, w - 90, y, 90, 24, 14, p.TextDim, TextAlignmentOptions.MidlineRight);
                    var x = 0f;
                    foreach (var preset in Theme.AccentPresets)
                    {
                        var hex = preset;
                        var selected = string.Equals(color.Value, hex, StringComparison.OrdinalIgnoreCase);
                        if (selected) UiKit.Icon(c, "ring", UiKit.Circle, x - 3, y + 27, 34, 34, Color.white);
                        var swatch = UiKit.Icon(c, "swatch", UiKit.Circle, x, y + 30, 28, 28, Theme.Hex(hex));
                        UiKit.Hit(swatch, () => { color.Value = hex; _needsDetail = true; }, clip);
                        x += 35.4f;
                    }
                    Color.RGBToHSV(Theme.Hex(color.Value), out var hue, out _, out _);
                    UiKit.Slider(c, 0, y + 66, w, hue, t =>
                    {
                        var rgb = (Color32)Color.HSVToRGB(Mathf.Clamp01(t), 0.62f, 1f);
                        color.Value = $"#{rgb.r:X2}{rgb.g:X2}{rgb.b:X2}";
                        if (hexLabel != null) hexLabel.text = color.Value;
                    }, clip, UiKit.Hue);
                    return y + 106f;
                }
                default:
                    Log.Warn("Menu", $"No control for setting type {setting.GetType().Name} ('{setting.Key}').");
                    return y;
            }
        }

        private static string Format(FloatSetting f)
        {
            if (f.Step >= 1f) return Mathf.RoundToInt(f.Value).ToString();
            return f.Value.ToString(f.Step >= 0.1f ? "0.0" : "0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        private float BuildProfiles(Palette p, float w)
        {
            var c = _detailContent!;
            var clip = _detailViewport;
            var profiles = AetherClient.Profiles;
            UiKit.Label(c, "Profiles", 0, 0, w, 32, 24, p.Text, TextAlignmentOptions.MidlineLeft, true);
            UiKit.Label(c, "Each profile stores every module, setting and keybind. Changes save automatically.", 0, 36, w, 44, 14, p.TextDim, TextAlignmentOptions.TopLeft, false, true);
            var y = 88f;
            if (profiles == null)
            {
                UiKit.Label(c, "Profiles are unavailable; see the log.", 0, y, w, 24, 15, p.TextDim);
                return y + 30f;
            }

            foreach (var name in profiles.List())
            {
                var profileName = name;
                var active = string.Equals(name, profiles.Active, StringComparison.OrdinalIgnoreCase);
                var normal = active ? Theme.WithAlpha(Theme.Accent, 0.24f) : p.PanelHigh;
                var row = UiKit.Panel(c, "profile", 0, y, w, 38, normal, 10f);
                UiKit.Icon(row.transform, "dot", UiKit.Circle, 14, 14, 10, 10, active ? Theme.Accent : Theme.WithAlpha(p.TextDim, 0.5f));
                UiKit.Label(row.transform, name, 34, 0, w - 110, 38, 16, p.Text, TextAlignmentOptions.MidlineLeft, active);
                if (active) UiKit.Label(row.transform, "Active", w - 70, 0, 58, 38, 13, Color.Lerp(Theme.Accent, Color.white, 0.4f), TextAlignmentOptions.MidlineRight);
                var hit = UiKit.Hit(row, () => { if (!active) { _confirmDelete = null; profiles.Switch(profileName); _needsBuild = true; } }, clip);
                hit.Hover = over => { if (row != null) row.color = over ? Color.Lerp(normal, Color.white, 0.08f) : normal; };
                y += 44f;
            }

            y += 6f;
            UiKit.Panel(c, "divider", 0, y, w, 1, p.Stroke, 0f);
            y += 14f;
            var half = (w - 8f) / 2f;
            UiKit.Button(c, "New from current", 0, y, w, 36, () => { profiles.CreateFromCurrent(); _needsBuild = true; }, Theme.WithAlpha(Theme.Accent, 0.85f), Color.white, 16, clip);
            y += 44f;
            UiKit.Button(c, "Export", 0, y, half, 34, profiles.ExportActive, null, null, 15, clip);
            UiKit.Button(c, "Import", half + 8f, y, half, 34, () => { profiles.ImportPending(); _needsBuild = true; }, null, null, 15, clip);
            y += 42f;
            var confirming = _confirmDelete == profiles.Active;
            UiKit.Button(c, confirming ? $"Really delete '{profiles.Active}'?" : "Delete active profile", 0, y, w, 34, () =>
            {
                if (_confirmDelete == profiles.Active) { _confirmDelete = null; profiles.Delete(profiles.Active); _needsBuild = true; }
                else { _confirmDelete = profiles.Active; _needsDetail = true; }
            }, confirming ? new Color(0.75f, 0.24f, 0.3f) : (Color?)null, null, 15, clip);
            y += 44f;
            UiKit.Label(c, "Export writes to the exports folder. Import reads .json files from the imports folder. Rename profiles in the launcher.", 0, y, w, 70, 13, Theme.WithAlpha(p.TextDim, 0.85f), TextAlignmentOptions.TopLeft, false, true);
            return y + 76f;
        }

        // ---- on-panel keyboard (VR search) ------------------------------------------------

        private void BuildKeyboard(Palette p)
        {
            const float x0 = ListX, w = 740f, h = 212f, y0 = BodyY + BodyH - h;
            var board = UiKit.Panel(_canvas, "keyboard", x0, y0, w, h, p.PanelHigh, 14f);
            UiKit.Hit(board, () => { }); // swallow presses between keys
            var rows = new[] { "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
            const float key = 64f, gap = 8f;
            for (var r = 0; r < rows.Length; r++)
            {
                var row = rows[r];
                var rowW = row.Length * key + (row.Length - 1) * gap;
                var x = (w - rowW) / 2f;
                foreach (var ch in row)
                {
                    var letter = ch;
                    UiKit.Button(board.transform, letter.ToString(), x, 12 + r * 48f, key, 40, () => Type(char.ToLowerInvariant(letter)), p.Panel, null, 18);
                    x += key + gap;
                }
            }
            const float by = 12f + 3 * 48f;
            UiKit.Button(board.transform, "Clear", 14, by, 110, 40, () => { _search = ""; _listScroll = 0f; _needsBuild = true; }, p.Panel, null, 16);
            UiKit.Button(board.transform, "Space", 132, by, 350, 40, () => Type(' '), p.Panel, null, 16);
            UiKit.Button(board.transform, "Delete", 490, by, 110, 40, Backspace, p.Panel, null, 16);
            UiKit.Button(board.transform, "Done", 608, by, 118, 40, () => { _searchFocused = false; _needsBuild = true; }, Theme.WithAlpha(Theme.Accent, 0.85f), Color.white, 16);
        }
    }
}
