using System;
using System.Runtime.CompilerServices;
using Aether.Runtime.Logging;
using UnityEngine;

namespace Aether.Client.Game
{
    /// <summary>
    /// The only window the client has into Gorilla Tag. Everything it exposes is read-only
    /// and local: where the player's head and hands are, and what room they are in.
    /// </summary>
    public interface IGameAdapter
    {
        /// <summary>True once the game's player objects exist.</summary>
        bool Ready { get; }
        Transform? Head { get; }
        /// <summary>The camera drawn to the monitor window while a headset is worn (Gorilla Tag's third-person camera), or null if there is none.</summary>
        Camera? DesktopCamera { get; }
        Transform? LeftHand { get; }
        Transform? RightHand { get; }
        string? LocalPlayerName { get; }
        bool InRoom { get; }
        bool RoomIsPrivate { get; }
        string? RoomName { get; }
        int RoomPlayerCount { get; }
    }

    /// <summary>Camera-only fallback used when the game's types are missing or have changed.</summary>
    public sealed class NullGameAdapter : IGameAdapter
    {
        private Camera? _camera;
        public bool Ready => Head != null;
        public Transform? Head
        {
            get
            {
                if (_camera == null) _camera = Camera.main;
                return _camera != null ? _camera.transform : null;
            }
        }
        public Camera? DesktopCamera => null;
        public Transform? LeftHand => null;
        public Transform? RightHand => null;
        public string? LocalPlayerName => null;
        public bool InRoom => false;
        public bool RoomIsPrivate => false;
        public string? RoomName => null;
        public int RoomPlayerCount => 0;
    }

    /// <summary>
    /// Reads from Gorilla Tag's own classes. This is the only file that references
    /// Assembly-CSharp, so a game update that renames something breaks here and nowhere else.
    /// Each access sits in its own non-inlined method so a missing member surfaces as a
    /// catchable exception instead of failing the whole class.
    /// </summary>
    public sealed class GorillaAdapter : IGameAdapter
    {
        private bool _roomFault;

        /// <summary>Returns a working adapter, or the fallback if the game's types cannot be used.</summary>
        public static IGameAdapter Create()
        {
            try
            {
                var adapter = new GorillaAdapter();
                adapter.Probe();
                return adapter;
            }
            catch (Exception ex) when (ex is TypeLoadException || ex is MissingFieldException || ex is MissingMethodException || ex is MissingMemberException)
            {
                Log.Error("Game", "Gorilla Tag's classes are not what this client was built against; using the camera-only fallback. Hand attachment and room info are unavailable until AETHER is updated.", ex);
                return new NullGameAdapter();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Probe()
        {
            _ = GorillaTagger.hasInstance;
            _ = typeof(NetworkSystem).Name;
        }

        public bool Ready => TaggerReady();
        public Transform? Head => TaggerReady() ? HeadOf() : null;
        public Transform? LeftHand => TaggerReady() ? LeftOf() : null;

        private Camera? _desktopCamera;
        private float _nextDesktopCameraSearch;
        public Camera? DesktopCamera
        {
            get
            {
                if (!TaggerReady()) return null;
                if (_desktopCamera == null && Time.unscaledTime >= _nextDesktopCameraSearch)
                {
                    _nextDesktopCameraSearch = Time.unscaledTime + 1f; // the search walks a hierarchy; not every frame
                    _desktopCamera = ThirdPersonCameraOf();
                }
                return _desktopCamera != null && _desktopCamera.isActiveAndEnabled ? _desktopCamera : null;
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Camera? ThirdPersonCameraOf()
        {
            var rig = GorillaTagger.Instance.thirdPersonCamera;
            return rig != null ? rig.GetComponentInChildren<Camera>(true) : null;
        }
        public Transform? RightHand => TaggerReady() ? RightOf() : null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TaggerReady() => GorillaTagger.hasInstance && GorillaTagger.Instance != null && GorillaTagger.Instance.mainCamera != null;
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Transform HeadOf() => GorillaTagger.Instance.mainCamera.transform;
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Transform LeftOf() => GorillaTagger.Instance.leftHandTransform;
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Transform RightOf() => GorillaTagger.Instance.rightHandTransform;

        public string? LocalPlayerName => Room(() => NetworkSystem.Instance.GetMyNickName(), null);
        public bool InRoom => Room(() => NetworkSystem.Instance.InRoom, false);
        public bool RoomIsPrivate => Room(() => NetworkSystem.Instance.SessionIsPrivate, false);
        public string? RoomName => Room(() => NetworkSystem.Instance.RoomName, null);
        public int RoomPlayerCount => Room(() => NetworkSystem.Instance.RoomPlayerCount, 0);

        /// <summary>Room queries fail soft: the first failure is logged once, later ones return the fallback.</summary>
        private T Room<T>(Func<T> read, T fallback)
        {
            if (_roomFault) return fallback;
            try
            {
                return NetworkReady() ? read() : fallback;
            }
            catch (Exception ex)
            {
                _roomFault = true;
                Log.Error("Game", "Reading room information failed; room info is disabled for this session.", ex);
                return fallback;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool NetworkReady() => NetworkSystem.Instance != null;
    }
}
