using Microsoft.Extensions.Logging;
using PoproshaykaBot.Core.Diagnostics;
using PoproshaykaBot.Core.Infrastructure.Runtime;
using PoproshaykaBot.Core.Tests.Server;
using System.ComponentModel;

namespace PoproshaykaBot.Core.Tests.Infrastructure.Runtime;

[TestFixture]
public sealed class MemoryWatchdogTests
{
    [TestCase(typeof(OutOfMemoryException))]
    [TestCase(typeof(Win32Exception))]
    public void Ошибка_своего_процесса_пропускает_тик_а_следующий_снова_проверяет_порог(Type errorType)
    {
        var logger = new RecordingLogger<MemoryWatchdog>();
        var sink = new MemoryUsageSink();
        var exception = (Exception)Activator.CreateInstance(errorType)!;
        var flushed = false;
        var stopped = false;
        const long overSelfLimit = (1L << 30) + 1;
        var reads = 0;
        using var watchdog = new MemoryWatchdog(logger, () => flushed = true, sink,
            () => ++reads == 1 ? throw exception : overSelfLimit,
            () =>
            {
                Assert.That(flushed, Is.True);
                stopped = true;
            });

        watchdog.Check();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sink.Last, Is.Null);
            Assert.That(sink.CaptureHistory().Single().Stage, Is.EqualTo(MemorySampleStage.OwnProcess));
            Assert.That(logger.Entries.Where(entry => entry.Level == LogLevel.Warning).Single().Exception, Is.SameAs(exception));
            Assert.That(stopped, Is.False);
        }

        watchdog.Check();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reads, Is.EqualTo(2));
            Assert.That(sink.Last?.SelfBytes, Is.EqualTo(overSelfLimit));
            Assert.That(sink.Last?.SelfThresholdBytes, Is.EqualTo(1L << 30));
            Assert.That(sink.Last?.TotalThresholdBytes, Is.EqualTo(2L << 30));
            var sample = sink.CaptureHistory()[^1];
            Assert.That(sample.Stage, Is.EqualTo(MemorySampleStage.Complete));
            Assert.That(sample.AvailableCommitBytes, Is.GreaterThanOrEqualTo(0));
            Assert.That(sample.SystemProcessCount, Is.Positive);
            Assert.That(stopped, Is.True);
        }
    }
}
