using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Jump_Bruteforcer.UI;

internal sealed class MapHost : Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
