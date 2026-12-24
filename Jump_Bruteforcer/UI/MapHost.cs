using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Jump_Bruteforcer.UI;

// Arrange the whole map before applying its zoom transform. Only the viewport clips it.
internal sealed class MapHost : Canvas
{
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
