using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace DataPuppy
{
    /// <summary>
    /// Listens to the Microsoft-Windows-Kernel-Network event provider, which reports every TCP and UDP
    /// send and receive with the owning process id and byte count. No driver and no packet contents.
    /// 64-bit only: the offsets below are for the x64 structures in evntrace.h / evntcons.h.
    /// </summary>
    sealed class NetTrace : IDisposable
    {
        const string SessionName = "WildernessDigital-DataPuppy";
        static readonly Guid KernelNetwork = new Guid("7DD42A49-5329-4832-8DFD-43D979153A88");

        // Microsoft-Windows-Kernel-Process: tells us a program's name the moment it starts.
        static readonly Guid KernelProcess = new Guid("22FB2CD6-0E7B-422B-A0C7-2FAD1FD0E716");

        internal const int PropsSize = 120, LogfileSize = 448;
        const uint RealTimeMode = 0x100, ModeEventRecord = 0x10000000;

        delegate void RecordCallback(IntPtr record);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern uint StartTraceW(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern uint ControlTraceW(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")]
        static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint code, byte level,
            ulong matchAny, ulong matchAll, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern ulong OpenTraceW(IntPtr logfile);
        [DllImport("advapi32.dll")]
        static extern uint ProcessTrace([In] ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")]
        static extern uint CloseTrace(ulong handle);

        /// <summary>pid, bytes, true when received. Called on the trace thread.</summary>
        public Action<int, long, bool> Traffic;
        /// <summary>pid and Windows' internal path (\Device\HarddiskVolume3\...) of a program that just started. Called on the trace thread.</summary>
        public Action<int, string> Started;
        /// <summary>Raised if listening stops by itself.</summary>
        public Action<string> Stopped;

        RecordCallback callback;            // kept alive for native code
        ulong session, trace;
        volatile bool stopping;

        static IntPtr MakeProps()
        {
            int size = PropsSize + (SessionName.Length + 1) * 2;
            IntPtr p = Marshal.AllocHGlobal(size);
            for (int i = 0; i < size; i++) Marshal.WriteByte(p, i, 0);
            Marshal.WriteInt32(p, 0, size);                 // Wnode.BufferSize
            Marshal.WriteInt32(p, 40, 1);                   // Wnode.ClientContext: QPC clock
            Marshal.WriteInt32(p, 44, 0x20000);             // Wnode.Flags: WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 64);                  // BufferSize (KB)
            Marshal.WriteInt32(p, 52, 16);                  // MinimumBuffers
            Marshal.WriteInt32(p, 56, 64);                  // MaximumBuffers
            Marshal.WriteInt32(p, 64, (int)RealTimeMode);   // LogFileMode
            Marshal.WriteInt32(p, 68, 1);                   // FlushTimer (seconds)
            Marshal.WriteInt32(p, 116, PropsSize);          // LoggerNameOffset
            return p;
        }

        static void StopSession()
        {
            IntPtr p = MakeProps();
            try { ControlTraceW(0, SessionName, p, 1); }
            finally { Marshal.FreeHGlobal(p); }
        }

        public void Start()
        {
            if (IntPtr.Size != 8) throw new InvalidOperationException("DataPuppy needs 64-bit Windows.");
            StopSession();  // left over if the app was killed

            IntPtr props = MakeProps();
            uint rc;
            try { rc = StartTraceW(out session, SessionName, props); }
            finally { Marshal.FreeHGlobal(props); }
            if (rc != 0) throw new System.ComponentModel.Win32Exception((int)rc);

            Guid g = KernelNetwork;
            rc = EnableTraceEx2(session, ref g, 1, 255, 0x30, 0, 0, IntPtr.Zero);   // IPv4 + IPv6 keywords
            if (rc != 0) { StopSession(); throw new System.ComponentModel.Win32Exception((int)rc); }

            // Only used to name programs that close quickly, so carry on without it if it's refused.
            Guid kp = KernelProcess;
            EnableTraceEx2(session, ref kp, 1, 4, 0x10, 0, 0, IntPtr.Zero);   // process start and stop

            callback = OnRecord;
            IntPtr log = Marshal.AllocHGlobal(LogfileSize);
            IntPtr name = Marshal.StringToHGlobalUni(SessionName);
            for (int i = 0; i < LogfileSize; i++) Marshal.WriteByte(log, i, 0);
            Marshal.WriteIntPtr(log, 8, name);                                              // LoggerName
            Marshal.WriteInt32(log, 28, unchecked((int)(RealTimeMode | ModeEventRecord)));  // ProcessTraceMode
            Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(callback)); // EventRecordCallback
            trace = OpenTraceW(log);
            int err = Marshal.GetLastWin32Error();
            Marshal.FreeHGlobal(name);
            Marshal.FreeHGlobal(log);
            if (trace == ulong.MaxValue) { StopSession(); throw new System.ComponentModel.Win32Exception(err); }

            var t = new Thread(delegate()
            {
                uint r = ProcessTrace(new ulong[] { trace }, 1, IntPtr.Zero, IntPtr.Zero);
                if (!stopping && Stopped != null) Stopped("Windows stopped the traffic feed (code " + r + "). Restart DataPuppy.");
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.AboveNormal;
            t.Start();
        }

        void OnRecord(IntPtr rec)
        {
            try
            {
                Guid provider = ReadGuid(rec, 24);                // EventHeader.ProviderId
                if (provider == KernelProcess) { OnProcess(rec); return; }
                if (provider != KernelNetwork) return;

                bool v6, received;
                switch ((ushort)Marshal.ReadInt16(rec, 40))   // EventDescriptor.Id
                {
                    case 10: case 42: v6 = false; received = false; break;   // TCP / UDP sent
                    case 11: case 43: v6 = false; received = true; break;    // TCP / UDP received
                    case 26: case 58: v6 = true; received = false; break;
                    case 27: case 59: v6 = true; received = true; break;
                    default: return;
                }
                int addr = v6 ? 16 : 4;
                int len = (ushort)Marshal.ReadInt16(rec, 86);
                if (len < 8 + addr * 2) return;
                IntPtr data = Marshal.ReadIntPtr(rec, 96);
                int pid = Marshal.ReadInt32(data, 0);
                long size = (uint)Marshal.ReadInt32(data, 4);
                var a = new byte[addr]; var b = new byte[addr];
                Marshal.Copy(new IntPtr(data.ToInt64() + 8), a, 0, addr);
                Marshal.Copy(new IntPtr(data.ToInt64() + 8 + addr), b, 0, addr);
                if (IsInternet(a, b) && Traffic != null) Traffic(pid, size, received);
            }
            catch { /* never let an exception cross into native code */ }
        }

        static Guid ReadGuid(IntPtr p, int offset)
        {
            var b = new byte[16];
            Marshal.Copy(new IntPtr(p.ToInt64() + offset), b, 0, 16);
            return new Guid(b);
        }

        void OnProcess(IntPtr rec)
        {
            if ((ushort)Marshal.ReadInt16(rec, 40) != 1 || Started == null) return;   // 1 = ProcessStart
            int len = (ushort)Marshal.ReadInt16(rec, 86);
            if (len < 8) return;
            var data = new byte[len];
            Marshal.Copy(Marshal.ReadIntPtr(rec, 96), data, 0, len);
            string image = FindImage(data);
            if (image != null) Started(BitConverter.ToInt32(data, 0), image);
        }

        /// <summary>
        /// The process id always comes first, but what sits between it and the path differs between Windows
        /// versions, so look for the path itself.
        /// </summary>
        internal static string FindImage(byte[] data)
        {
            byte[] mark = System.Text.Encoding.Unicode.GetBytes("\\Device\\");
            for (int i = 4; i + mark.Length <= data.Length; i++)
            {
                int j = 0;
                while (j < mark.Length && data[i + j] == mark[j]) j++;
                if (j < mark.Length) continue;
                int end = i;
                while (end + 1 < data.Length && (data[end] != 0 || data[end + 1] != 0)) end += 2;
                return System.Text.Encoding.Unicode.GetString(data, i, end - i);
            }
            return null;
        }

        /// <summary>False for traffic that stays on this PC or the local network, which costs no data.</summary>
        internal static bool IsInternet(byte[] a, byte[] b)
        {
            if (a.Length == 4) return !IsLocal4(a, 0) || !IsLocal4(b, 0);
            if (IsMapped4(a) && IsMapped4(b)) return !IsLocal4(a, 12) || !IsLocal4(b, 12);
            if (IsLocal6(a) || IsLocal6(b)) return false;
            for (int i = 0; i < 8; i++) if (a[i] != b[i]) return true;
            return false;   // same /64: two machines on the same network
        }

        static bool IsLocal4(byte[] x, int o)
        {
            byte p = x[o], q = x[o + 1];
            return p == 0 || p == 10 || p == 127 || p >= 224
                || (p == 172 && q >= 16 && q < 32) || (p == 192 && q == 168)
                || (p == 169 && q == 254) || (p == 100 && q >= 64 && q < 128);
        }

        static bool IsMapped4(byte[] x)
        {
            for (int i = 0; i < 10; i++) if (x[i] != 0) return false;
            return x[10] == 0xFF && x[11] == 0xFF;
        }

        static bool IsLocal6(byte[] x)
        {
            if (x[0] == 0xFF || (x[0] & 0xFE) == 0xFC || (x[0] == 0xFE && (x[1] & 0xC0) == 0x80)) return true;
            for (int i = 0; i < 15; i++) if (x[i] != 0) return false;
            return x[15] <= 1;
        }

        public void Dispose()
        {
            if (stopping) return;
            stopping = true;
            if (session != 0) StopSession();
            if (trace != 0 && trace != ulong.MaxValue) CloseTrace(trace);
        }
    }
}
