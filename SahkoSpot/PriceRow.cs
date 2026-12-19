using System;
using Microsoft.Maui.Graphics;

namespace Sahkonhinta_App
{
    // Row item for the two price ListViews (MainPage.xaml). This replaces the legacy
    // anonymous-type projection (`new { date, value, color }`) so the DataTemplates can
    // carry x:DataType and XamlC compiles the six {Binding}s - the "Binding could be
    // compiled" warnings are gone with a named type. The property names match the
    // {Binding} paths and the old anonymous type exactly; compiled bindings resolve
    // against this type, so the names must not drift. DrawChart reads .value/.date
    // through dynamic - same members, same names, unchanged.
    public class PriceRow
    {
        public DateTime date { get; set; }
        public double value { get; set; }
        public Color color { get; set; }
    }
}