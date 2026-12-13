using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using GrabSHell.Core.Localization;

namespace GrabSHell.App;

/// <summary>Translated texts, in XAML as {a:T key} and in code as T.S("key").</summary>
public sealed class T(string key) : MarkupExtension
{
    public static string S(string key, params object[] args) => Texts.Get(key, args);

    public static FlowDirection Direction =>
        CultureInfo.GetCultureInfo(Texts.Current).TextInfo.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    public override object ProvideValue(IServiceProvider serviceProvider) => S(key);
}
