using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.IO;
using KeepShell.Testing;
using KeepShell.Services.Platform;
using PoproshaykaBot.Core.Donations;
using PoproshaykaBot.Wpf.Tests.Support;
using PoproshaykaBot.Wpf.ViewModels;
using PoproshaykaBot.Wpf.Views;

namespace PoproshaykaBot.Wpf.Tests.Donations;

[TestFixture]
public sealed class DonateStreamLiveFeedTests
{
    [Test]
    public async Task ReconnectKeepsRowsAndStopCancelsFurtherRetries()
    {
        var attempts = 0;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var row = new DonateStreamHistoryEntry("message-1", null, "Тест", "Событие", 30m, true);
        async Task ListenAsync(string _, Action<string?> connected, Action<DonateStreamHistoryEntry> arrived, CancellationToken ct)
        {
            connected("Стример");
            arrived(row);
            if (Interlocked.Increment(ref attempts) == 1) throw new IOException();
            ready.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        }
        using var feed = new DonateStreamLiveFeed(ListenAsync);
        feed.Start("test");
        await ready.Task.WaitAsync(TimeSpan.FromSeconds(8));
        await feed.StopAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(feed.IsActive, Is.False);
            Assert.That(attempts, Is.EqualTo(2));
            Assert.That(feed.Rows.Select(x => x.Uid), Is.EqualTo(new[] { "message-1" }));
        }
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void SwitchingToHistoryDoesNotMixLiveRowsIntoTheArchive()
    {
        TestResources.Ensure();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var archive = new DonateStreamArchive(root.FullName);
            var batch = new DonateStreamHistoryBatch();
            batch.Add("account", new(1, 1, 1, [new("history", "2026-12-10", "Тест", "Из истории", 30m, true)]));
            var saved = archive.Save(batch);
            var prefs = new ShellPreferences(new MemorySettings()) { DonateStreamStartupAccount = saved.Account };
            prefs.SetDonateStreamAccountName(saved.Account, "Канал стримера");
            using var page = new DonationsPageViewModel(archive, () => throw new AssertionException("Не запрашивали кабинет"), prefs, new((_,_,_,ct) => Task.Delay(Timeout.InfiniteTimeSpan, ct)));
            var view = new DonationsPageView { DataContext = page };
            var window = new Window { Content = view };
            OffScreenWindow.Prepare(window, 900, 600);
            try
            {
                window.Show();
                var list = (ListBox)view.FindName("History");
                var past = (RadioButton)view.FindName("Past");
                var live = (RadioButton)view.FindName("New");
                Assert.That(list.ItemsSource, Is.SameAs(page.Live.Rows));
                past.IsChecked = true;
                VisualTestHost.Run(() => page.LoadAsync());
                window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
                Assert.That(list.ItemsSource, Is.SameAs(page.Entries));
                Assert.That(((CheckBox)view.FindName("StartupCatchUp")).IsChecked, Is.True);
                window.UpdateLayout();
                TestResources.CaptureAccountLayout(view, "donations-history-account", 900, 600);
                page.Live.Rows.Add(new("event", null, "Тест", "Из сокета", 30m, true));
                Assert.That(list.Items.OfType<DonateStreamHistoryEntry>().Any(row => row.Uid == "event"), Is.False);
                live.IsChecked = true;
                window.UpdateLayout();
                Assert.That(list.Items.OfType<DonateStreamHistoryEntry>().Single().Message, Is.EqualTo("Из сокета"));
                TestResources.CaptureAccountLayout(view, "donations-live", 900, 600);
                Assert.That(archive.Read(archive.Accounts().Single()).Single().Message, Is.EqualTo("Из истории"));
            }
            finally { window.Close(); }
        }
        finally { root.Delete(true); }
    }
}
