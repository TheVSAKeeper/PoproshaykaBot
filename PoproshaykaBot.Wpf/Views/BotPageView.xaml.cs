using System.Windows.Controls;
using System.Windows.Automation.Peers;
using KeepShell.Views;
using PoproshaykaBot.Wpf.ViewModels;

namespace PoproshaykaBot.Wpf.Views;

public partial class BotPageView : UserControl, IView<BotPageViewModel>
{
    protected override AutomationPeer OnCreateAutomationPeer() => new RetainedPageAutomationPeer(this);

    public BotPageView() => InitializeComponent();
}
