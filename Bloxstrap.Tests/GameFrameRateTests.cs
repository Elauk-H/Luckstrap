using System.Buffers.Binary;
using Bloxstrap.Utility;
using Xunit;

namespace Bloxstrap.Tests
{
    public class GameFrameRateTests
    {
        private const int Pid = 1234;
        private const long Frequency = 12000;

        private static byte[] Start(ulong chain, uint flags = 0)
        {
            byte[] payload = new byte[24];
            BinaryPrimitives.WriteUInt64LittleEndian(payload, chain);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(8), flags);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(12), 1); // SyncInterval 不是 Flags。
            return payload;
        }

        private static void Present(GameFrameRate.PresentWindow window, long tick, ulong chain = 1, int pid = Pid)
        {
            window.Record(pid, 7, 42, tick, Start(chain));
            window.Record(pid, 7, 43, tick + 1, new byte[4]);
        }

        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        [InlineData(120)]
        [InlineData(240)]
        public void BatchedDelivery_UsesEventIntervalsNotCallbackOrPollingTime(int fps)
        {
            var window = new GameFrameRate.PresentWindow(Pid, Frequency, 0);
            for (int i = 0; i <= fps; i++)
                Present(window, i * Frequency / fps);

            Assert.Equal(fps, window.Read(Frequency + 1));
            Assert.Equal(fps, window.Read(2 * Frequency));
        }

        [Fact]
        public void OtherProcessesAndSecondaryChainsNeverAddToTheMainChain()
        {
            var window = new GameFrameRate.PresentWindow(Pid, Frequency, 0);
            for (int i = 0; i <= 120; i++)
            {
                Present(window, i * 100, pid: Pid + 1);
                if (i % 2 == 0) Present(window, i * 100);
                if (i % 4 == 0) Present(window, i * 100 + 2, 0x100000001UL);
            }

            Assert.Equal(60, window.Read(12003));
            for (int i = 1; i <= 30; i++)
                Present(window, 12002 + i * 400, 0x100000001UL);
            Assert.Equal(30, window.Read(24003));
        }

        [Fact]
        public void OnlySuccessfulNonTestPresentsOnTheSameThreadCount()
        {
            var window = new GameFrameRate.PresentWindow(Pid, Frequency, 0);
            byte[] success = new byte[4];
            for (int i = 0; i <= 30; i++)
            {
                long now = i * 400;
                window.Record(Pid, 7, 42, now, Start(1));
                window.Record(Pid, 8, 42, now + 1, Start(1, flags: 1));
                window.Record(Pid, 8, 43, now + 2, success);
                window.Record(Pid + 1, 7, 43, now + 3, success);
                window.Record(Pid, 7, 43, now + 4, success);
                window.Record(Pid, 7, 42, now + 100, Start(1));
                window.Record(Pid, 7, 43, now + 101, [1, 0, 0x7a, 8]); // DXGI_STATUS_OCCLUDED
                window.Record(Pid, 7, 42, now + 200, Start(1));
                window.Record(Pid, 7, 43, now + 201, [5, 0, 0x7a, 0x88]);
                window.Record(Pid, 7, 42, now + 300, [1, 2]);
                window.Record(Pid, 7, 43, now + 301, success);
            }
            Assert.Equal(30, window.Read(12302));
        }

        [Fact]
        public void WindowFollowsRateChangesAndIgnoresDuplicateOrLateSamples()
        {
            var window = new GameFrameRate.PresentWindow(Pid, Frequency, 0);
            for (int i = 0; i <= 60; i++) Present(window, i * 200);
            for (int i = 1; i <= 120; i++) Present(window, 12000 + i * 100);
            Present(window, 24000);
            Present(window, 23950);
            Assert.Equal(120, window.Read(24001));
        }

        [Fact]
        public void StartupPauseAndResume_NeverReuseStaleFrames()
        {
            var window = new GameFrameRate.PresentWindow(Pid, Frequency, 0);
            Assert.Null(window.Read(0));
            Assert.False(window.Silent(0));
            Assert.True(window.Silent(6 * Frequency));
            for (int i = 0; i <= 60; i++) Present(window, 6 * Frequency + i * 200);
            Assert.False(window.Silent(7 * Frequency));
            Assert.Equal(60, window.Read(7 * Frequency + 1));
            Assert.Null(window.Read(10 * Frequency));
            Present(window, 10 * Frequency);
            Assert.Null(window.Read(10 * Frequency + 1));
        }

        [Fact]
        public void AnIsolatedSecondaryPresentCannotKeepTheOldMainChainAlive()
        {
            var window = new GameFrameRate.PresentWindow(Pid, Frequency, 0);
            for (int i = 0; i <= 60; i++) Present(window, i * 200);
            Present(window, 18000, 2);
            Assert.Null(window.Read(39000));
        }

        [Fact]
        public void InvalidPid_DoesNotOpenATraceAndCanBeDisposedTwice()
        {
            using var source = new GameFrameRate(0);
            Assert.True(source.Unavailable);
            Assert.Null(source.ReadFps());
            source.Dispose();
            Assert.Null(source.ReadFps());
        }
    }
}
