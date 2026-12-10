using System;
using System.Collections;
using System.IO;
using System.Linq;
using Aether.Client;
using Aether.Runtime.Logging;
using UnityEngine;

/// <summary>
/// Development host for the AETHER client: a small standalone scene that loads the same
/// client assemblies the game does, with the camera-only game adapter. Run it normally to
/// use the menu with the mouse (Right Shift toggles it), or with "-shots &lt;dir&gt;" to
/// render a fixed set of states to PNG files and exit.
/// </summary>
public sealed class SandboxDriver : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot() => new GameObject("SandboxDriver").AddComponent<SandboxDriver>();

    private Camera _camera;
    private int _errors;

    private IEnumerator Start()
    {
        Application.logMessageReceived += (message, stack, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) _errors++;
        };
        BuildScene();

        var pluginDir = Path.Combine(Application.temporaryCachePath, "aether-plugin");
        Directory.CreateDirectory(pluginDir);
        File.WriteAllText(Path.Combine(pluginDir, "version.txt"), "0.1.0");
        var sink = new UnitySink();
        ClientBootstrap.Start(pluginDir, sink);

        var args = Environment.GetCommandLineArgs();
        var index = Array.IndexOf(args, "-shots");
        if (index < 0 || index + 1 >= args.Length)
        {
            yield return new WaitForSeconds(0.6f);
            AetherClient.Menu?.Open();
            yield break;
        }

        var outDir = args[index + 1];
        Directory.CreateDirectory(outDir);
        _watchdogDir = outDir;
        Invoke(nameof(Watchdog), 90f);
        yield return Wait(1.2f);
        var menu = AetherClient.Menu;
        var runtime = AetherClient.Runtime;
        if (menu == null || runtime == null)
        {
            Debug.LogError("AETHER did not create its menu.");
            Finish(outDir, sink);
            yield break;
        }

        yield return Shot(outDir, "01-hud-only");
        menu.Open();
        yield return Wait(0.6f);
        yield return Shot(outDir, "02-menu-all");

        menu.Select(runtime.Modules.Find("Theme"));
        yield return Wait(0.3f);
        yield return Shot(outDir, "03-theme-detail");

        menu.Select(runtime.Modules.Find("Menu Layout"));
        yield return Wait(0.3f);
        yield return Shot(outDir, "04-layout-detail");

        var perf = runtime.Modules.Find("Performance Stats");
        if (perf != null) { perf.Favorite = true; runtime.Modules.SetEnabled(perf, true); }
        var clock = runtime.Modules.Find("Clock");
        if (clock != null) runtime.Modules.SetEnabled(clock, true);
        menu.SetFilter("Performance");
        menu.Select(perf);
        yield return Wait(0.5f);
        yield return Shot(outDir, "05-performance-category");

        menu.SetFilter("Movement");
        menu.Select(null);
        yield return Wait(0.3f);
        yield return Shot(outDir, "06-empty-category");

        menu.SetFilter("All");
        menu.SetSearch("hud", true);
        yield return Wait(0.3f);
        yield return Shot(outDir, "07-search");

        menu.SetSearch("");
        menu.ShowProfiles();
        AetherClient.Profiles?.CreateFromCurrent();
        yield return Wait(0.4f);
        yield return Shot(outDir, "08-profiles");

        // A second look: another palette and accent, to check theming really re-skins everything.
        var theme = runtime.Modules.Find("Theme");
        if (theme != null)
        {
            foreach (var setting in theme.Settings)
            {
                if (setting is Aether.Runtime.Modules.ChoiceSetting choice && choice.Key == "palette") choice.Value = "Midnight";
                if (setting is Aether.Runtime.Modules.ColorSetting color) color.Value = "#3FD0C9";
            }
        }
        menu.ShowProfiles(false);
        menu.Select(runtime.Modules.Find("Hand Trails"));
        yield return Wait(0.4f);
        yield return Shot(outDir, "09-midnight-teal");

        menu.Close();
        yield return Wait(0.5f);

        // The utility modules: switch them all on, take a screenshot through the module, switch them off.
        var useful = new[] { "Speedometer", "Battery", "Position", "Stopwatch", "Volume", "Break Reminder", "Desktop FOV", "Frame Limit", "Room Alerts", "Screenshot" };
        foreach (var name in useful)
        {
            var module = runtime.Modules.Find(name);
            if (module == null) { Debug.LogError("Missing module " + name); continue; }
            runtime.Modules.SetEnabled(module, true);
        }
        yield return Wait(1.5f);
        yield return Shot(outDir, "10-utility-modules");
        yield return Wait(3.5f); // the screenshot timer is 3 seconds by default
        var shots = Aether.Client.Modules.ScreenshotModule.Folder;
        _useful = $"screenshotsSaved={(Directory.Exists(shots) ? Directory.GetFiles(shots, "*.png").Length : 0)}\nscreenshotStillOn={runtime.Modules.Find("Screenshot")?.Enabled}\n";
        foreach (var name in useful)
        {
            var module = runtime.Modules.Find(name);
            if (module != null) runtime.Modules.SetEnabled(module, false);
        }

        // Button modules show Run instead of a switch.
        menu.Open();
        menu.SetSearch("");
        menu.SetFilter("Misc");
        menu.Select(runtime.Modules.Find("Quit Game"));
        yield return Wait(0.4f);
        yield return Shot(outDir, "11-misc-buttons");
        menu.Close();
        yield return Wait(0.2f);

        // The movement modules: there is no game player here, so each must switch on, wait without errors, and switch off.
        var movement = new[] { "Fly", "Platforms", "Speed Boost", "Gravity", "Glide", "Noclip", "Long Arms", "Checkpoint", "Dash", "Iron Man", "Rewind", "Elevator", "Slide Control", "Grapple" };
        var movementOn = 0;
        foreach (var name in movement)
        {
            var module = runtime.Modules.Find(name);
            if (module == null) { Debug.LogError("Missing module " + name); continue; }
            runtime.Modules.SetEnabled(module, true);
            if (module.Enabled) movementOn++;
        }
        yield return Wait(0.5f);
        foreach (var name in movement)
        {
            var module = runtime.Modules.Find(name);
            if (module != null) runtime.Modules.SetEnabled(module, false);
        }
        _useful += $"movementSwitchedOn={movementOn}/{movement.Length}\nmovementObjectsLeft={GameObject.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(t => t.name.StartsWith("AetherMovement") || t.name == "AetherGrapple")}\n";
        yield return Wait(0.2f);

        // WASD: hold W on a virtual keyboard and check the main camera, and only it, walks forward.
        var wasd = runtime.Modules.Find("WASD");
        var head = AetherClient.Game.Head;
        if (wasd != null && head != null)
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            var start = head.position;
            runtime.Modules.SetEnabled(wasd, true);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.W));
            yield return Wait(0.5f);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return Wait(0.1f);
            var moved = head.position - start;
            _wasd = $"wasdForward={Vector3.Dot(moved, head.forward):0.00}\nwasdVertical={moved.y:0.00}\n";
            if (Vector3.Dot(moved, head.forward) < 0.5f) Debug.LogError($"WASD did not move the main camera (moved {moved}).");
            runtime.Modules.SetEnabled(wasd, false);
            head.position = start;
        }
        else Debug.LogError("WASD module or main camera missing.");

        AetherClient.Profiles?.SaveNow();
        Finish(outDir, sink);
    }

    private string _watchdogDir;
    private string _wasd = "";
    private string _useful = "";

    /// <summary>An exception inside the shot coroutine ends it silently; never leave the player running forever.</summary>
    private void Watchdog()
    {
        File.WriteAllText(Path.Combine(_watchdogDir, "result.txt"), "timeout=the shot sequence did not finish within 90 seconds; see player.log\n");
        Application.Quit(1);
    }

    private void Finish(string outDir, UnitySink sink)
    {
        File.WriteAllText(Path.Combine(outDir, "result.txt"),
            _wasd + _useful + $"unityErrors={_errors}\naetherErrors={sink.Errors}\naetherWarnings={sink.Warnings}\nmodules={AetherClient.Runtime?.Modules.All.Count ?? 0}\n" +
            $"enabled={string.Join(",", AetherClient.Runtime?.Modules.All.Where(m => m.Enabled).Select(m => m.Name) ?? Enumerable.Empty<string>())}\n");
        Application.Quit(_errors + sink.Errors > 0 ? 1 : 0);
    }

    private static IEnumerator Wait(float seconds)
    {
        var until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private IEnumerator Shot(string dir, string name)
    {
        yield return new WaitForEndOfFrame();
        const int w = 1600, h = 900;
        var target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var previous = _camera.targetTexture;
        _camera.targetTexture = target;
        Canvas.ForceUpdateCanvases();
        _camera.Render();
        RenderTexture.active = target;
        var texture = new Texture2D(w, h, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        texture.Apply();
        RenderTexture.active = null;
        _camera.targetTexture = previous;
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), texture.EncodeToPNG());
        Destroy(texture);
        target.Release();
        Destroy(target);
    }

    private void BuildScene()
    {
        var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        _camera = cameraObject.AddComponent<Camera>();
        _camera.transform.position = new Vector3(0f, 1.5f, 0f);
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = new Color(0.36f, 0.52f, 0.42f);
        _camera.fieldOfView = 60f;
        _camera.nearClipPlane = 0.05f;

        var light = new GameObject("Sun").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        // A few shapes so the menu has something behind it, as it would in the game.
        // Lit shaders are stripped from a scene-less build; an always-included unlit one is enough here.
        var shader = Shader.Find("Sprites/Default");
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.localScale = new Vector3(4f, 1f, 4f);
        floor.GetComponent<Renderer>().material = new Material(shader) { color = new Color(0.27f, 0.40f, 0.30f) };
        for (var i = 0; i < 7; i++)
        {
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.transform.position = new Vector3(-6f + i * 2f, 2f, 5f + (i % 3) * 2f);
            trunk.transform.localScale = new Vector3(0.6f, 2f, 0.6f);
            trunk.GetComponent<Renderer>().material = new Material(shader) { color = new Color(0.42f, 0.31f, 0.22f) };
        }
    }

    private sealed class UnitySink : ILogSink
    {
        public int Errors, Warnings;
        public void Write(LogLevel level, string source, string message, Exception ex)
        {
            var text = $"[AETHER] [{source}] {message}" + (ex == null ? "" : "\n" + ex);
            if (level == LogLevel.Error) { Errors++; Debug.LogWarning("AETHER-ERROR " + text); }
            else if (level == LogLevel.Warn) { Warnings++; Debug.LogWarning(text); }
            else Debug.Log(text);
        }
    }
}
