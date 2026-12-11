using PoproshaykaBot.Core.Broadcast;
using PoproshaykaBot.Core.Chat;
using PoproshaykaBot.Core.Chat.AutomaticMessages;
using PoproshaykaBot.Core.Chat.Handlers;
using PoproshaykaBot.Core.Infrastructure.Events;
using PoproshaykaBot.Core.Infrastructure.Events.Lifecycle;
using PoproshaykaBot.Core.Infrastructure.Events.Streaming;
using PoproshaykaBot.Core.Platforms;
using PoproshaykaBot.Core.Server;
using PoproshaykaBot.Core.Settings;
using PoproshaykaBot.Core.Settings.Stores;
using PoproshaykaBot.Core.Twitch.Chat;
using PoproshaykaBot.Core.YouTube.Streaming;

namespace PoproshaykaBot.Core.Tests.Chat.AutomaticMessages;

[TestFixture]
public sealed class AutomaticMessageLifecycleTests
{
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task ConnectionGreeting_OnlyRetriesWithinItsOriginalStream(bool ended, bool newStream)
    {
        using var directory = new TestProfile();
        var channel = new ChannelKey(StreamingPlatform.YouTube, "education");
        var events = new InMemoryEventBus(NullLogger<InMemoryEventBus>.Instance);
        var catalog = new ChannelCatalogStore(filePath: directory.PathFor("channels.json"));
        catalog.Mutate(data => data.Channels.Add(new()
        {
            Platform = channel.Platform,
            ChannelId = channel.ChannelId,
            IsConfigured = true,
        }));
        var app = new SettingsManager(NullLogger<SettingsManager>.Instance, directory.PathFor("settings.json"));
        var rules = new AutomaticMessageStore(app, new PollsStore(filePath: directory.PathFor("polls.json")),
            filePath: directory.PathFor("automatic-messages.json"));
        var youtube = Substitute.For<IYouTubeActiveBroadcastSource>();
        var original = new YouTubeBroadcastSummary("video-a", channel.ChannelId, "Образование", "chat-a", "Live", DateTimeOffset.UnixEpoch);
        youtube.GetActiveBroadcast(channel).Returns(original);
        var platform = Substitute.For<IChatPlatform>();
        platform.Id.Returns(channel.Platform);
        platform.IsEnabled.Returns(true);
        platform.IsConnected.Returns(true);
        var messenger = Substitute.For<IPlatformMessenger>();
        platform.Messenger.Returns(messenger);
        var sent = new TrackedChatSend(ChatEnqueueResult.Queued, Task.FromResult(
            new ChatAccountSendResult(ChatEnqueueResult.Queued, ChatDeliveryStatus.Sent)));
        messenger.SendTrackedTo(Arg.Any<ChatOrigin>(), Arg.Any<string>(), ChatSendCategory.Greeting, Arg.Any<CommandResponseMark>())
            .Returns(new TrackedChatSend(ChatEnqueueResult.NotConnected), sent);
        await using var overlay = new SseService(app, new ObsChatStore(events, filePath: directory.PathFor("overlay.json")),
            NullLogger<SseService>.Instance, new SseChannelOptions(), new SseClientRegistry(), new SseDropMetrics());
        var dispatcher = new AutomaticMessageDispatcher(rules, new ChatPlatformRegistry([platform]), new PlatformChannelRegistry(),
            catalog, new DefaultBroadcastPlatformTargetsProvider(), new BroadcastProfilesStore(filePath: directory.PathFor("profiles.json")),
            youtube, events, overlay, TimeProvider.System, NullLogger<AutomaticMessageDispatcher>.Instance);
        using var lifecycle = new AutomaticMessageLifecycle(dispatcher, events);

        await events.PublishAsync(new BotJoinedChannel(channel.Platform, "Образование"));
        if (ended)
        {
            await events.PublishAsync(new StreamWentOffline(channel.Platform, "Образование", ChannelId: channel.ChannelId));
        }

        youtube.GetActiveBroadcast(channel).Returns(newStream ? original with { VideoId = "video-b", LiveChatId = "chat-b" } : original);
        await dispatcher.RetryWaitingAsync(channel.Platform);
        await dispatcher.RetryWaitingAsync(channel.Platform);

        messenger.Received(ended || newStream ? 1 : 2).SendTrackedTo(
            Arg.Is<ChatOrigin>(origin => origin.Channel == channel && origin.ChatId == "chat-a"),
            app.Current.ChatMessages.Connection, ChatSendCategory.Greeting, Arg.Any<CommandResponseMark>());
        messenger.DidNotReceive().SendTrackedTo(Arg.Is<ChatOrigin>(origin => origin.ChatId == "chat-b"),
            Arg.Any<string>(), Arg.Any<ChatSendCategory>(), Arg.Any<CommandResponseMark>());
    }

    private sealed class TestProfile : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("automatic-message-lifecycle");

        public string PathFor(string name) => Path.Combine(_root.FullName, name);

        public void Dispose() => _root.Delete(recursive: true);
    }
}
