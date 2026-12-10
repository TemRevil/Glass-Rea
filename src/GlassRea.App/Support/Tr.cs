using GlassRea.Core.Text;
using Microsoft.UI.Xaml.Markup;

namespace GlassRea.App.Support;

/// <summary>A text in XAML, in the chosen language: <c>Text="{l:Tr Text='Daily limit'}"</c> (Core/Text/L.cs).</summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class Tr : MarkupExtension
{
    public string Text { get; set; } = "";

    protected override object ProvideValue() => L.T(Text);
}
