using System;
using Microsoft.Maui.Graphics;

namespace Sahkonhinta_App
{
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

        public Color color { get; set; }
    }
}