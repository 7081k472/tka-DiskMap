using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Scanner.Design;

public sealed class SectionHeading : TextBlock
{
    public SectionHeading()
    {
        FontSize = 14; FontWeight = FontWeights.SemiBold;
        SetResourceReference(ForegroundProperty, "TextBrush");
    }
}
