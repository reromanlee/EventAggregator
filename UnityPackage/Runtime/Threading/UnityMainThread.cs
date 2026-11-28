using System.Threading;
using UnityEngine;

namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Captures the Unity main thread identifier on subsystem registration and editor load so background
    /// publishers avoid main-thread-affine <see cref="UnityEngine.Object"/> native calls.
    /// </summary>
    internal static class UnityMainThread
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        private static int mainThreadId = -1;
#endif

        /// <summary>
        /// True when executing on the Unity main thread (always true on single-threaded WebGL player builds).
        /// Uses an acquire read for cold paths that have not executed a prior memory fence.
        /// </summary>
        internal static bool IsCurrent
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return true;
#else
                return Thread.CurrentThread.ManagedThreadId == Volatile.Read(ref mainThreadId);
#endif
            }
        }

        /// <summary>
        /// Fence-free main-thread check valid after an acquire barrier (such as reading <see cref="EventBus"/> groups).
        /// Avoids adding a per-listener IL2CPP memory fence on hot delivery loops.
        /// </summary>
        internal static bool IsCurrentRelaxed
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return true;
#else
                return Thread.CurrentThread.ManagedThreadId == mainThreadId;
#endif
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void CaptureOnSubsystemRegistration()
        {
            Capture();
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void CaptureOnEditorLoad()
        {
            Capture();
        }
#endif

        internal static void Capture()
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            Volatile.Write(ref mainThreadId, Thread.CurrentThread.ManagedThreadId);
#endif
        }
    }
}
