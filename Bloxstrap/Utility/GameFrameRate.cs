using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Bloxstrap.Utility
{
    // 统计 DXGI 成功提交的帧，不代表显示器实际显示的帧数。
    internal sealed class GameFrameRate : IDisposable
    {
        private static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        private readonly PresentWindow _window;
        private readonly object _gate = new();
        private volatile bool _stopped;
        private ulong _session;
        private ulong _consumer = ulong.MaxValue;

        internal GameFrameRate(int processId)
        {
            _window = new PresentWindow(processId, Stopwatch.Frequency, Stopwatch.GetTimestamp());
            if (processId <= 0 || !OperatingSystem.IsWindowsVersionAtLeast(10) ||
                RuntimeInformation.ProcessArchitecture != Architecture.X64)
            {
                _stopped = true;
                return;
            }

            try
            {
                new Thread(() => Consume(processId)) { IsBackground = true, Name = "Luckstrap DXGI" }.Start();
            }
            catch (Exception) { _stopped = true; }
        }

        internal bool Unavailable => _stopped || _window.Silent(Stopwatch.GetTimestamp());
        internal int? ReadFps() => _stopped ? null : _window.Read(Stopwatch.GetTimestamp());

        private unsafe void Consume(int processId)
        {
            ulong consumer = ulong.MaxValue;
            EventCallback callback = OnEvent;
            try
            {
                AppDomain.CurrentDomain.ProcessExit += OnExit;
                fixed (char* name = $"Luckstrap-DXGI-{processId}-{Guid.NewGuid():N}")
                {
                    lock (_gate)
                    {
                        if (_stopped) return;
                        var properties = new TraceProperties
                        {
                            Size = (uint)sizeof(TraceProperties),
                            ClientContext = 1, // QPC，和 Stopwatch.GetTimestamp 共用时基
                            Flags = 0x20000, // WNODE_FLAG_TRACED_GUID
                            LogFileMode = 0x100, // EVENT_TRACE_REAL_TIME_MODE，不写 ETL 文件
                            FlushTimer = 1,
                            LoggerNameOffset = 120
                        };
                        if (StartTraceW(out ulong session, name, &properties) != 0) return;
                        _session = session;
                        if (!EnablePresents(session, processId)) return;

                        var log = new TraceLog
                        {
                            LoggerName = name,
                            Mode = 0x100 | 0x1000 | 0x10000000, // REAL_TIME | RAW_TIMESTAMP | EVENT_RECORD
                            Callback = Marshal.GetFunctionPointerForDelegate(callback)
                        };
                        _consumer = consumer = OpenTraceW(&log);
                    }
                    if (consumer != ulong.MaxValue && !_stopped)
                        ProcessTrace(&consumer, 1, 0, 0);
                }
            }
            catch (Exception) { /* 系统不支持跟踪时，悬浮球其余功能仍然可用。 */ }
            finally
            {
                Dispose();
                GC.KeepAlive(callback);
                AppDomain.CurrentDomain.ProcessExit -= OnExit;
            }
        }

        private static unsafe bool EnablePresents(ulong session, int pid)
        {
            // EVENT_FILTER_EVENT_ID: FilterIn、保留字节、Count、两个事件 ID。
            ushort* ids = stackalloc ushort[] { 1, 2, 42, 43 };
            Filter* filters = stackalloc Filter[2];
            filters[0] = new Filter { Data = &pid, Size = sizeof(int), Type = 0x80000004 }; // PID
            filters[1] = new Filter { Data = ids, Size = 8, Type = 0x80000200 }; // EVENT_ID
            var options = new EnableParameters { Version = 2, Filters = filters, Count = 2 };
            Guid provider = Dxgi;
            return EnableTraceEx2(session, &provider, 1, 4, 0x2, 0, 0, &options) == 0;
        }

        private unsafe void OnEvent(EventRecord* record)
        {
            if (_stopped || record->Provider != Dxgi || record->Version != 0 ||
                (record->Flags & 0x20) != 0 || record->UserData == null) return; // 排除 32 位模板
            try
            {
                _window.Record(record->Pid, record->Tid, record->Id, record->Timestamp,
                    new ReadOnlySpan<byte>(record->UserData, record->Length));
            }
            catch (Exception) { /* 托管异常不能穿过 ETW 回调边界。 */ }
        }

        private void OnExit(object? sender, EventArgs e) => Dispose();

        public unsafe void Dispose()
        {
            lock (_gate)
            {
                _stopped = true;
                // 先关闭实时消费者，确保即使停止会话失败，ProcessTrace 也会返回。
                if (_consumer != ulong.MaxValue)
                {
                    CloseTrace(_consumer);
                    _consumer = ulong.MaxValue;
                }
                if (_session == 0) return;
                // 仅操作本实例成功创建的句柄。失败时保留句柄，供消费线程 finally 再尝试一次。
                var properties = new TraceProperties { Size = (uint)sizeof(TraceProperties), LoggerNameOffset = 120 };
                uint result = ControlTraceW(_session, null, &properties, 1);
                if (result is 0 or 234 or 4201) // 成功、已停止但返回缓冲不足、会话已不存在
                    _session = 0;
            }
        }

        internal sealed class PresentWindow(int processId, long frequency, long startedAt)
        {
            // ProcessTrace 在同一个消费线程上依次调用 Record；UI 只读已完成的帧。
            private readonly Dictionary<int, ulong> _pending = new();
            private readonly Queue<(ulong Chain, long Tick)> _samples = new();
            private long _latest = -1;

            internal void Record(int pid, int tid, ushort id, long tick, ReadOnlySpan<byte> payload)
            {
                if (pid != processId) return;
                if (id == 42)
                {
                    _pending.Remove(tid);
                    // Microsoft-Windows-DXGI PresentStart v0 (x64): 交换链标识、Flags、SyncInterval…
                    if (payload.Length < 12 || (BinaryPrimitives.ReadUInt32LittleEndian(payload[8..]) & 1) != 0)
                        return; // DXGI_PRESENT_TEST 不提交帧
                    ulong chain = BinaryPrimitives.ReadUInt64LittleEndian(payload);
                    if (chain != 0 && _pending.Count < 256) _pending[tid] = chain;
                    return;
                }

                // PresentStop v0: 只计 S_OK，排除遮挡、失败和没有对应开始事件的记录。
                if (id != 43 || !_pending.Remove(tid, out ulong completed) || payload.Length < 4 ||
                    BinaryPrimitives.ReadUInt32LittleEndian(payload) != 0) return;

                lock (_samples)
                {
                    if (tick <= _latest) return;
                    _latest = tick;
                    while (_samples.Count >= 4096 || _samples.TryPeek(out var oldest) && tick - oldest.Tick > frequency)
                        _samples.Dequeue();
                    _samples.Enqueue((completed, tick));
                }
            }

            internal bool Silent(long now)
            {
                lock (_samples) return now - Math.Max(startedAt, _latest) >= 5 * frequency;
            }

            internal int? Read(long now)
            {
                lock (_samples)
                {
                    // 实时 ETW 会成批投递，以最后一帧为窗口终点，另用当前 QPC 判定是否过期。
                    if (_samples.Count < 2 || now - _latest >= 2 * frequency) return null;
                    var chains = new Dictionary<ulong, (long First, long Last, int Count)>();
                    foreach (var (chain, tick) in _samples)
                    {
                        chains.TryGetValue(chain, out var previous);
                        chains[chain] = (previous.Count == 0 ? tick : previous.First, tick, previous.Count + 1);
                    }
                    var main = chains.Values.MaxBy(c => (c.Count, c.Last));
                    long elapsed = main.Last - main.First;
                    if (elapsed < frequency / 4 || now - main.Last >= 2 * frequency) return null;
                    return (int)Math.Round((main.Count - 1) * (double)frequency / elapsed);
                }
            }
        }

        // Windows SDK evntrace.h / evntcons.h 的 x64 布局；只声明实际使用的成员。
        [StructLayout(LayoutKind.Explicit, Size = 120 + 256)] // EVENT_TRACE_PROPERTIES + UTF-16 会话名
        private struct TraceProperties
        {
            [FieldOffset(0)] public uint Size;
            [FieldOffset(40)] public uint ClientContext;
            [FieldOffset(44)] public uint Flags;
            [FieldOffset(64)] public uint LogFileMode;
            [FieldOffset(68)] public uint FlushTimer;
            [FieldOffset(116)] public uint LoggerNameOffset;
        }

        [StructLayout(LayoutKind.Explicit, Size = 448)] // EVENT_TRACE_LOGFILEW
        private unsafe struct TraceLog
        {
            [FieldOffset(8)] public char* LoggerName;
            [FieldOffset(28)] public uint Mode;
            [FieldOffset(424)] public nint Callback;
        }

        [StructLayout(LayoutKind.Explicit, Size = 112)] // EVENT_RECORD
        private unsafe struct EventRecord
        {
            [FieldOffset(4)] public ushort Flags;
            [FieldOffset(8)] public int Tid;
            [FieldOffset(12)] public int Pid;
            [FieldOffset(16)] public long Timestamp;
            [FieldOffset(24)] public Guid Provider;
            [FieldOffset(40)] public ushort Id;
            [FieldOffset(42)] public byte Version;
            [FieldOffset(86)] public ushort Length;
            [FieldOffset(96)] public byte* UserData;
        }

        [StructLayout(LayoutKind.Explicit, Size = 48)] // ENABLE_TRACE_PARAMETERS v2
        private unsafe struct EnableParameters
        {
            [FieldOffset(0)] public uint Version;
            [FieldOffset(32)] public Filter* Filters;
            [FieldOffset(40)] public uint Count;
        }

        [StructLayout(LayoutKind.Sequential)]
        private unsafe struct Filter
        {
            public void* Data;
            public uint Size, Type;
        }

        private unsafe delegate void EventCallback(EventRecord* record);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        private static extern unsafe uint StartTraceW(out ulong session, char* name, TraceProperties* properties);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        private static extern unsafe uint EnableTraceEx2(ulong session, Guid* provider, uint control, byte level,
            ulong any, ulong all, uint timeout, EnableParameters* parameters);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        private static extern unsafe ulong OpenTraceW(TraceLog* log);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        private static extern unsafe uint ProcessTrace(ulong* handles, uint count, nint start, nint end);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        private static extern uint CloseTrace(ulong handle);

        [DllImport("advapi32.dll", ExactSpelling = true)]
        private static extern unsafe uint ControlTraceW(ulong session, char* name, TraceProperties* properties, uint control);
    }
}
