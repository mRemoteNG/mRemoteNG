using System;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace mRemoteNG.Connection.Protocol.VNC
{
    /// <summary>
    /// Reports the moment a VncSharp session loses its place in the RFB stream.
    /// </summary>
    /// <remarks>
    /// When VncSharp's zlib inflater throws partway through a ZRLE rectangle, the rest of
    /// that rectangle stays in the socket and every following read parses pixel data as
    /// message headers. VncSharp catches and ignores each of those exceptions, so the
    /// session only looks frozen, and the stall watchdog needs its full timeout to notice.
    /// The exceptions themselves are the earliest sign, and they are only observable as
    /// first-chance exceptions.
    ///
    /// Only exceptions that mean the stream is corrupt count: a zlib error or an unknown
    /// message or encoding, thrown inside <c>VncClient.GetRfbUpdates</c>. Socket timeouts
    /// and IO errors are normal on an idle or closing session and are ignored.
    /// </remarks>
    internal static class VncDesyncMonitor
    {
        private static int _installed;

        [ThreadStatic] private static bool _inHandler;

        /// <summary>
        /// Raised on the VncSharp worker thread that hit the error, with that thread's
        /// managed id. Handlers must be quick and must not block.
        /// </summary>
        public static event Action<int> Desynced;

        public static void Install()
        {
            if (Interlocked.Exchange(ref _installed, 1) == 1) return;
            AppDomain.CurrentDomain.FirstChanceException += OnFirstChance;
        }

        internal static bool IsDesyncException(Exception ex)
        {
            if (ex is VncSharpCore.VncProtocolException) return true;
            string name = ex.GetType().FullName;
            return name != null && name.StartsWith("VncSharpCore.zlib.NET.", StringComparison.Ordinal);
        }

        private static void OnFirstChance(object sender, FirstChanceExceptionEventArgs e)
        {
            // Cheap checks first: this runs for every exception thrown in the process.
            if (_inHandler || Desynced == null || !IsDesyncException(e.Exception)) return;

            _inHandler = true;
            try
            {
                if (OnUpdateLoop())
                    Desynced?.Invoke(Environment.CurrentManagedThreadId);
            }
            catch
            {
                // Never let a monitor take the application down.
            }
            finally
            {
                _inHandler = false;
            }
        }

        private static bool OnUpdateLoop()
        {
            foreach (StackFrame frame in new StackTrace(false).GetFrames())
            {
                System.Reflection.MethodBase method = frame.GetMethod();
                if (method?.Name == "GetRfbUpdates" && method.DeclaringType?.FullName == "VncSharpCore.VncClient")
                    return true;
            }
            return false;
        }
    }
}
