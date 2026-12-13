using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace PoproshaykaBot.Wpf.Views;

internal sealed class RetainedPageAutomationPeer : UserControlAutomationPeer
{
    public RetainedPageAutomationPeer(UserControl page) : base(page)
    {
        // PageHost сохраняет свёрнутую страницу в дереве. При возврате UI Automation
        // должна заново получить её элементы, даже если уже запомнила пустой список.
        page.IsVisibleChanged += (_, _) => ResetChildrenCache();
    }

    protected override List<AutomationPeer> GetChildrenCore() =>
        Owner.IsVisible ? base.GetChildrenCore() : [];
}
