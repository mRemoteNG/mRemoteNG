using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace mRemoteNG.Security
{
    /// <summary>
    /// CVE-2023-30367 mitigation modelled on KeePassXC's Windows process DACL hardening. Replaces the process
    /// DACL so other non-elevated processes of the same user (the password-dumper PoC runs as the user) can no
    /// longer open it for memory reads or code injection; they keep only terminate, query-limited and wait rights.
    /// Administrators using SeDebugPrivilege are not stopped: no user-mode program can prevent that.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class ProcessHardening
    {
        private const uint ProcessTerminate = 0x0001;
        private const uint ProcessQueryLimitedInformation = 0x1000;
        private const uint Synchronize = 0x00100000;
        private const uint ProcessAllAccess = 0x001FFFFF;
        private const int SeKernelObject = 6;
        private const uint DaclSecurityInformation = 0x00000004;
        private const uint ProtectedDaclSecurityInformation = 0x80000000;

        /// <summary>Rights left to the user's other processes: enough for Task Manager and single-instance checks.</summary>
        internal const uint UserAllowedRights = ProcessTerminate | ProcessQueryLimitedInformation | Synchronize;

        /// <summary>Hardens the running process; failures are returned, never thrown, so startup is not blocked.</summary>
        public static Exception? TryApplyToCurrentProcess()
        {
            try
            {
                Apply(GetCurrentProcess());
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        /// <summary>Replaces the DACL of the given process handle (which needs WRITE_DAC) with the hardened one.</summary>
        public static void Apply(IntPtr processHandle)
        {
            byte[] dacl = BuildDacl(WindowsIdentity.GetCurrent().User!);
            GCHandle pinned = GCHandle.Alloc(dacl, GCHandleType.Pinned);

            // Pinned so the native call sees a stable pointer to the ACL bytes.
            try
            {
                uint result = SetSecurityInfo(processHandle, SeKernelObject,
                    DaclSecurityInformation | ProtectedDaclSecurityInformation,
                    IntPtr.Zero, IntPtr.Zero, pinned.AddrOfPinnedObject(), IntPtr.Zero);

                // A non-zero Win32 error means the DACL was not applied.
                if (result != 0)
                    throw new Win32Exception((int)result);
            }
            finally
            {
                pinned.Free();
            }
        }

        /// <summary>Protected DACL: current user gets limited rights, SYSTEM keeps full access (as in KeePassXC).</summary>
        internal static byte[] BuildDacl(SecurityIdentifier user)
        {
            RawAcl acl = new(GenericAcl.AclRevision, 2);
            acl.InsertAce(0, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, unchecked((int)UserAllowedRights),
                user, false, null));
            acl.InsertAce(1, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, unchecked((int)ProcessAllAccess),
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), false, null));

            byte[] binary = new byte[acl.BinaryLength];
            acl.GetBinaryForm(binary, 0);
            return binary;
        }

        /// <summary>
        /// Image path of another process using only PROCESS_QUERY_LIMITED_INFORMATION, which hardened processes
        /// still grant; Process.MainModule needs memory-read rights and fails against them.
        /// </summary>
        public static string? TryGetImagePath(int processId)
        {
            IntPtr handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);

            // Zero means the process is gone or refuses even limited queries.
            if (handle == IntPtr.Zero)
                return null;

            try
            {
                StringBuilder buffer = new(32768);
                int size = buffer.Capacity;
                return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString(0, size) : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder exeName, ref int size);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern uint SetSecurityInfo(IntPtr handle, int objectType, uint securityInfo,
            IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);
    }
}
