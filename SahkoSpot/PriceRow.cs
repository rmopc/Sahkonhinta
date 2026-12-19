using System;
using Microsoft.Maui.Graphics;

namespace Sahkonhinta_App
{
<<<<<<< HEAD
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
=======
    // One row of the price ListViews on the HINNAT page. This used to be an
    // anonymous type ({ date, value, color }) built in MainPage.xaml.cs; it got a
    // name so MainPage.xaml can put x:DataType on the two DataTemplates, which is
    // what turns those six bindings into compiled bindings and silences the
    // "Binding could be compiled to improve runtime performance" XamlC warnings
    // (IMPLEMENTATION.md H24). The property names are deliberately identical to
    // the old anonymous type, so the XAML bindings and the dynamic DrawChart
    // priceData path needed no changes. Lowercase names follow the sibling Price
    // class in Price.cs (legacy style, and compiled bindings are case-sensitive).
    public class PriceRow
    {
        public DateTime date { get; set; }

        public double value { get; set; }

>>>>>>> 8d7c980ab5439eda03c88779f43dd9d93ac02a51
        public Color color { get; set; }
    }
}