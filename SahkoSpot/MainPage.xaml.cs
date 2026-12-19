using System;
using System.Collections.Generic;
using System.Linq;
// Stage 2 (Xamarin.Forms -> .NET MAUI): `using Xamarin.Forms;` and
// `using Xamarin.Essentials;` are removed. MAUI supplies these namespaces as implicit
// global usings (Microsoft.Maui.Controls for the page types, Microsoft.Maui.Graphics for
// Color, Microsoft.Maui.Storage for Preferences, Microsoft.Maui.ApplicationModel for
// AppInfo - see Microsoft.Maui.Controls.Globs.props), so nothing is added here. If a
// future file needs them explicitly, write them out; do not re-add the Xamarin ones.
// 2026-12-08 build fix (CS0103 x7): `AbsoluteLayoutFlags` changed namespaces between XF and
// MAUI. Xamarin.Forms defined it in Xamarin.Forms, so the `using Xamarin.Forms;` removed in
// Stage 2 used to cover it; MAUI 9 defines it in Microsoft.Maui.Layouts, which is NOT one of
// the Globs.props implicit global usings (verified in the 9.0.111 Microsoft.Maui.dll
// metadata: public enum, same members as the XF one). The seven SetLayoutFlags calls in the
// Aurora chart code below need it — per the note above, written out explicitly.
using Microsoft.Maui.Layouts;
using Newtonsoft.Json;
using System.Net.Http;
using Newtonsoft.Json.Linq;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Sahkonhinta_App.Services;

namespace Sahkonhinta_App
{
    public partial class MainPage : TabbedPage
    {
        DateTime today = DateTime.Today;

        // Haetaan oikea aikavyöhyke, käytetään listaamaan vuorokauden tunteja alempana
        TimeZoneInfo localTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Helsinki");

        double taxPercentage;
        double spotProvision;
        DayPriceData todayData = null;
        DayPriceData tomorrowData = null;
        bool isChartVisible = false;
        bool isShowingTomorrow = false;
        bool isShowingFifteenMinutes = false; // Toggle for 15-minute vs hourly view
        dynamic currentPriceDataToday = null;
        dynamic currentPriceDataTomorrow = null;

        public MainPage()
        {           
            InitializeComponent();

            // Ladataan veroprosentti
            // Stage 2: Xamarin.Essentials.Preferences -> SettingsStore, the single
            // reader/writer for the two settings keys (see Services/SettingsStore.cs).
            // The defaults stay at the call sites, exactly as before (F8).
            if (SettingsStore.ContainsKey(SettingsStore.TaxKey))
            {
                taxPercentage = SettingsStore.Get(SettingsStore.TaxKey, 1.10);
            }
            else
            {
                // Asetetaan oletus-veroprosentti, mikäli sitä ei ole tallennettu tai jos se on tyhjä
                taxPercentage = 1.0;
            }

            //Ladataan spot-provisio
            if (SettingsStore.ContainsKey(SettingsStore.ProvisionKey))
            {
                spotProvision = SettingsStore.Get(SettingsStore.ProvisionKey, 0.0);
            }
            else
            {
                //Asetetaan oletus-spot-provisio, mikäli sitä ei ole tallennettu tai jos se on tyhjä
                spotProvision = 0.0;
            }

            //Asetetaan spot-provision syöttökenttään placeholder-arvo, joka on sama kuin aiemmin syötetty arvo
            spotInputField.Placeholder = spotProvision.ToString("0.00");

            UpdateTaxLabel();
            statusField.IsVisible = false;

            // Delay the data fetch to happen after page is displayed
            // Stage 2: Xamarin.Forms.Device.BeginInvokeOnMainThread -> the page's
            // dispatcher. BindableObject's ctor captures the current thread's
            // dispatcher (this page is built on the main looper), and the
            // FindDispatcher() fallback throws instead of returning null, so this
            // is never null; on Android Dispatch is always a Handler.Post, so the
            // fetch stays deferred exactly as before. Verified at MAUI 9.0.111 and
            // 10.0.130 — IMPLEMENTATION.md H19. No MAUI 10 change needed here.
            Dispatcher.Dispatch(async () => {
                await Task.Delay(100); // Small delay to ensure UI is ready
                await FetchJsonDataAsync();
            });
        }

        async Task FetchJsonDataAsync(bool forceRefresh = false)
        {
            try
            {
                // Use the caching service to get price data
                (todayData, tomorrowData) = await PriceDataService.GetPriceDataAsync(forceRefresh);

                if (todayData != null && todayData.Prices != null && todayData.Prices.Any())
                {
                    UpdateUIWithData();
                }
                else
                {
                    await DisplayAlert("Virhe datassa", "Hintatietoja ei voitu hakea.", "OK");
                }
            }
            catch (Exception e)
            {
                await DisplayAlert("Virhe", e.Message, "OK");
            }
        }

        void UpdateUIWithData()
        {
            if (todayData == null || todayData.Prices == null || !todayData.Prices.Any())
                return;

            var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, localTimeZone);

            ///////////////////////////////////////////////////
            /////           TODAY'S PRICES (FULL 24H)       /////
            //////////////////////////////////////////////////

            // Select price list based on interval toggle (hourly average or 15-minute)
            var todayPrices = isShowingFifteenMinutes
                ? todayData.FifteenMinutePrices ?? todayData.HourlyPrices
                : todayData.HourlyPrices ?? todayData.FifteenMinutePrices;

            // Calculate statistics
            var dailyMax = todayPrices.Max(x => x.value);
            var dailyMin = todayPrices.Min(x => x.value);
            var dailyAvg = todayPrices.Average(x => x.value);

            // Price display policy (2026-12-10): every price shows exactly two
            // decimals (F2, culture's decimal separator); tax percent one decimal.
            highPrice.Text = $"{(dailyMax / 10 * taxPercentage + spotProvision):F2} c/kWh";
            lowPrice.Text = $"{(dailyMin / 10 * taxPercentage + spotProvision):F2} c/kWh";
            avgPrice.Text = $"{(dailyAvg / 10 * taxPercentage + spotProvision):F2} c/kWh";

            // Find current price
            Services.Price currentPrice = null;
            if (isShowingFifteenMinutes)
            {
                // For 15-minute intervals, find the closest time slot
                currentPrice = todayPrices
                    .OrderBy(x => Math.Abs((TimeZoneInfo.ConvertTimeFromUtc(x.date, localTimeZone) - nowLocal).TotalMinutes))
                    .FirstOrDefault();
            }
            else
            {
                // For hourly averages, find the current hour
                var currentHour = nowLocal.Hour;
                currentPrice = todayPrices.FirstOrDefault(x =>
                    TimeZoneInfo.ConvertTimeFromUtc(x.date, localTimeZone).Hour == currentHour);
            }

            if (currentPrice != null)
            {
                priceFieldNow.Text = $"{(currentPrice.value / 10 * taxPercentage + spotProvision):F2} c/kWh";
            }
            else
            {
                priceFieldNow.Text = "- c/kWh";
            }

            // Tercile bounds of the day's displayed prices drive the semantic colors
            var displayedToday = todayPrices
                .Select(x => x.value / 10 * taxPercentage + spotProvision)
                .OrderBy(v => v)
                .ToList();
            var (lowBoundToday, midBoundToday) = GetTercileBounds(displayedToday);

            // Prepare display data with converted timezone and applied tax
            var rowsToday = todayPrices.Select(x =>
            {
                var displayValue = x.value / 10 * taxPercentage + spotProvision;
                return new PriceRow
                {
                    date = TimeZoneInfo.ConvertTimeFromUtc(x.date, localTimeZone),
                    value = displayValue,
                    color = GetPriceColor(displayValue, lowBoundToday, midBoundToday)
                };
            }).OrderBy(x => x.date).ToList();

            priceListView.ItemsSource = rowsToday;
            currentPriceDataToday = rowsToday;

            ///////////////////////////////////////////////////
            /////           TOMORROW'S PRICES (FULL 24H)    /////
            //////////////////////////////////////////////////

            // Only show tomorrow's data if we have more than 4 full hours (not just midnight hour)
            if (tomorrowData != null && tomorrowData.HourlyPrices?.Count > 4)
            {
                pricesTomorrowButton.IsEnabled = true;

                // Select price list based on interval toggle (hourly average or 15-minute)
                var tomorrowPrices = isShowingFifteenMinutes
                    ? tomorrowData.FifteenMinutePrices ?? tomorrowData.HourlyPrices
                    : tomorrowData.HourlyPrices ?? tomorrowData.FifteenMinutePrices;

                // Calculate tomorrow's statistics
                var dailyMaxTomorrow = tomorrowPrices.Max(x => x.value);
                var dailyMinTomorrow = tomorrowPrices.Min(x => x.value);
                var dailyAvgTomorrow = tomorrowPrices.Average(x => x.value);

                highPriceTomorrow.Text = $"{(dailyMaxTomorrow / 10 * taxPercentage + spotProvision):F2} c/kWh";
                lowPriceTomorrow.Text = $"{(dailyMinTomorrow / 10 * taxPercentage + spotProvision):F2} c/kWh";
                avgPriceTomorrow.Text = $"{(dailyAvgTomorrow / 10 * taxPercentage + spotProvision):F2} c/kWh";

                // Tercile bounds for tomorrow's displayed prices
                var displayedTomorrow = tomorrowPrices
                    .Select(x => x.value / 10 * taxPercentage + spotProvision)
                    .OrderBy(v => v)
                    .ToList();
                var (lowBoundTomorrow, midBoundTomorrow) = GetTercileBounds(displayedTomorrow);

                // Prepare display data
                var rowsTomorrow = tomorrowPrices.Select(x =>
                {
                    var displayValue = x.value / 10 * taxPercentage + spotProvision;
                    return new PriceRow
                    {
                        date = TimeZoneInfo.ConvertTimeFromUtc(x.date, localTimeZone),
                        value = displayValue,
                        color = GetPriceColor(displayValue, lowBoundTomorrow, midBoundTomorrow)
                    };
                }).OrderBy(x => x.date).ToList();

                priceListViewTomorrow.ItemsSource = rowsTomorrow;
                currentPriceDataTomorrow = rowsTomorrow;

                // Always show tomorrow's stats container when data is available
                tomorrowAvgStack.IsVisible = true;
                countedPricesTomorrow.IsVisible = true;
            }
            else
            {
                pricesTomorrowButton.IsEnabled = false;
                tomorrowAvgStack.IsVisible = false;
                countedPricesTomorrow.IsVisible = false;
            }

            // Draw chart if visible
            if (isChartVisible && currentPriceDataToday != null)
            {
                DrawChart(isShowingTomorrow && currentPriceDataTomorrow != null ? currentPriceDataTomorrow : currentPriceDataToday);
            }
        }

        private void pricesTomorrowButton_Clicked(object sender, EventArgs e)
        {            
            isShowingTomorrow = true;
            priceFieldLabel.Text = "HINNAT HUOMENNA";

            // Hide today's data
            priceListView.IsVisible = false;
            
            // Show tomorrow's data
            priceListViewTomorrow.IsVisible = true;
            tomorrowAvgStack.IsVisible = true;
            countedPricesTomorrow.IsVisible = true;

            // Update button styles
            pricesTodayButton.Style = (Style)Resources["SecondaryButtonStyle"];
            pricesTomorrowButton.Style = (Style)Resources["ModernButtonStyle"];

            // Update chart if visible
            if (isChartVisible)
            {
                UpdateUIWithData();
            }
        }

        private void pricesTodayButton_Clicked(object sender, EventArgs e)
        {
            isShowingTomorrow = false;
            priceFieldLabel.Text = "HINNAT TÄNÄÄN";

            // Show today's data
            priceListView.IsVisible = true;

            // Hide tomorrow's price list (but keep stats container visible if data exists)
            priceListViewTomorrow.IsVisible = false;

            // Update button styles
            pricesTodayButton.Style = (Style)Resources["ModernButtonStyle"];
            pricesTomorrowButton.Style = (Style)Resources["SecondaryButtonStyle"];

            // Update chart if visible
            if (isChartVisible)
            {
                UpdateUIWithData();
            }
        }

        private async void reloadButton_Clicked(object sender, EventArgs e)
        {
            priceFieldNow.Text = "Päivitetään...";
            //priceFieldToday.Text = "";
<<<<<<< HEAD
            // Awaited, not fire-and-forget: the un-awaited call tripped CS4014.
            // Safe as `async void` because this is a Button.Clicked handler
            // (XamlC binds void handlers) and FetchJsonDataAsync has its own
            // try/catch, so no exception can escape to the sync context.
            await FetchJsonDataAsync(forceRefresh: true);
=======
            // Deliberate fire-and-forget, kept exactly as the legacy build had it:
            // the handler is a void event handler and cannot await, the UI already
            // shows "Päivitetään...", and FetchJsonDataAsync catches its own
            // exceptions. The discard is what tells the compiler (and CS4014) that
            // dropping the Task is intentional.
            _ = FetchJsonDataAsync(forceRefresh: true);
>>>>>>> 8d7c980ab5439eda03c88779f43dd9d93ac02a51
        }

        private Task Wait()
        {
            return Task.Delay(500);
        }

        private void UpdateTaxLabel()
        {
            // Tax percent: one decimal (matches the "25,5%" preset button);
            // the spot-provision it may mention is a price: two decimals.
            if (spotProvision != 0)
            {
                taxLabel.Text = $"Kaikki hinnat alv {((taxPercentage - 1) * 100):F1}%, sis. spot-provision {spotProvision:F2} c/kWh";
            }
            else
            {
                taxLabel.Text = $"Kaikki hinnat alv {((taxPercentage - 1) * 100):F1}%";
            }
        }

        private async void tax_Clicked(object sender, EventArgs e)
        {
            Button button = (Button)sender;
            string buttonText = button.Text;
            settingsStatus.IsVisible = true;

            tax00.IsEnabled = true;
            tax10.IsEnabled = true;
            tax24.IsEnabled = true;
            button.IsEnabled = false;

            if (buttonText == "0%")
            {
                taxPercentage = 1;
            }
            else if (buttonText == "10%")
            {
                taxPercentage = 1.10;
            }
            else if (buttonText == "25,5%")
            {
                taxPercentage = 1.255;
            }

            // Tallennetaan asetettu veroprosentti, jotta se säilyy vaikka sovellus suljetaan 
            SettingsStore.Set(SettingsStore.TaxKey, taxPercentage);

            UpdateUIWithData();
            await Wait();
            settingsStatus.IsVisible = false;
            UpdateTaxLabel();
            CurrentPage = Children.First(x => x.Title == "HINNAT");
        }

        private async void OnEntryUnfocused(object sender, FocusEventArgs e)
        {
            settingsStatus.IsVisible = true;
            double parsedValue;
            if (!double.TryParse(((Entry)sender).Text, out parsedValue))
            {
                ((Entry)sender).Text = "";
                await DisplayAlert("Virhe", "Anna numeroarvot kahden desimaalin tarkkuudella", "OK");
            }
            else
            {
                if (!Regex.IsMatch(((Entry)sender).Text, @"[0-9]+(\.[0-9]*)?$"))
                {
                    ((Entry)sender).Text = "";
                    await DisplayAlert("Virhe", "Anna numeroarvot kahden desimaalin tarkkuudella", "OK");
                }
                else
                {
                    spotProvision = double.Parse(((Entry)sender).Text);

                    // Tallennetaan asetettu spot-provisio, jotta se säilyy vaikka sovellus suljetaan 
                    SettingsStore.Set(SettingsStore.ProvisionKey, spotProvision);

                    UpdateUIWithData();
                    await Wait();
                    settingsStatus.IsVisible = false;
                    UpdateTaxLabel();
                    CurrentPage = Children.First(x => x.Title == "HINNAT");
                }
            }
        }

        private void toggleChartButton_Clicked(object sender, EventArgs e)
        {
            isChartVisible = !isChartVisible;
            chartFrame.IsVisible = isChartVisible;
            toggleChartButton.Text = isChartVisible ? "Piilota kaavio" : "Näytä kaavio";

            if (isChartVisible)
            {
                UpdateUIWithData();
            }
        }

        private void toggleIntervalButton_Clicked(object sender, EventArgs e)
        {
            isShowingFifteenMinutes = !isShowingFifteenMinutes;
            toggleIntervalButton.Text = isShowingFifteenMinutes ? "Näytä tuntihinnat" : "Näytä 15 min hinnat";

            // Refresh the UI with the new interval selection
            UpdateUIWithData();
        }

        private void DrawChart(dynamic priceData)
        {
            chartContainer.Children.Clear();

            var priceList = new List<dynamic>(priceData);
            if (priceList.Count == 0) return;

            double maxPrice = priceList.Max(p => (double)p.value);
            double minPrice = priceList.Min(p => (double)p.value);
            double priceRange = maxPrice - minPrice;
            if (priceRange == 0) priceRange = 1;

            // Get actual container width, with a reasonable fallback. The old
            // Application.Current.MainPage?.Width ?? 360 read the very same object
            // (App.CreateWindow puts this page in the window and nothing reassigns
            // it - IMPLEMENTATION.md H20); Application.Current.MainPage is
            // [Obsolete] at MAUI 9 (CS0618), this.Width is not. The ?? 360 branch
            // only fired when MainPage was null, which cannot happen inside an
            // instance method of the page, so the reachable behaviour is identical.
            double chartWidth = chartContainer.Width > 0 && chartContainer.Width < 10000
                ? chartContainer.Width
                : this.Width - 70; // Account for frame margins/padding

            // Ensure we have a reasonable width
            if (chartWidth <= 0 || chartWidth > 10000)
            {
                chartWidth = 320;
            }

            double chartHeight = chartContainer.Height > 0 ? chartContainer.Height : chartContainer.HeightRequest;
            if (chartHeight <= 0)
            {
                chartHeight = 220;
            }

            const double axisLabelWidth = 40;
            const double rightPadding = 8;
            const double topPadding = 20;
            const double bottomPadding = 32;

            // Calculate drawable area - MUST stay within container bounds
            double drawableWidth = chartWidth - axisLabelWidth - rightPadding;
            double drawableHeight = chartHeight - topPadding - bottomPadding;

            // Calculate bar dimensions
            double slotWidth = drawableWidth / priceList.Count;
            double barWidth = Math.Max(2, Math.Min(slotWidth * 0.75, 18));
            double slotPadding = slotWidth - barWidth;
            double chartStartX = axisLabelWidth;

            // Aurora dark theme (dark-only)
            Color primaryTextColor = Color.FromArgb("#E6EBFF");
            Color secondaryTextColor = Color.FromArgb("#8FA0C9");
            Color axisTickColor = Color.FromArgb("#9FB0D8");
            Color axisLineColor = Color.FromArgb("#949FD8");

            // Tercile bounds drive the semantic bar colors (mint/amber/rose)
            var sortedChartValues = priceList.Select(p => (double)p.value).OrderBy(v => v).ToList();
            var (chartLowBound, chartMidBound) = GetTercileBounds(sortedChartValues);

            // Horizontal guides (max / mid / min) - ensure they don't exceed drawable width
            AddHorizontalGuide(topPadding, drawableWidth, axisLineColor, 1, 0.18);
            AddHorizontalGuide(topPadding + drawableHeight / 2, drawableWidth, axisLineColor, 0.8, 0.12);
            AddHorizontalGuide(topPadding + drawableHeight, drawableWidth, axisLineColor, 1, 0.18);

            // Price scale labels on the left
            // Stage 5 (F28): the rect value type is `Rect` in MAUI. Xamarin.Forms'
            // `Xamarin.Forms.Rectangle` has no MAUI counterpart with that name - MAUI's
            // Microsoft.Maui.Graphics has `Rect`/`RectF`, and the only type called
            // `Rectangle` in Microsoft.Maui.Controls is Shapes.Rectangle, a draw-geometry
            // element. AbsoluteLayout.SetLayoutBounds takes Microsoft.Maui.Graphics.Rect.
            AddYAxisLabel(maxPrice, new Rect(0, topPadding - 10, axisLabelWidth - 4, 16));
            AddYAxisLabel((maxPrice + minPrice) / 2, new Rect(0, topPadding + drawableHeight / 2 - 8, axisLabelWidth - 4, 16));
            AddYAxisLabel(minPrice, new Rect(0, topPadding + drawableHeight - 10, axisLabelWidth - 4, 16));

            for (int i = 0; i < priceList.Count; i++)
            {
                double price = (double)priceList[i].value;
                double normalized = (price - minPrice) / priceRange;
                double barHeight = Math.Max(3, normalized * drawableHeight);

                Color barColor = GetPriceColor(price, chartLowBound, chartMidBound);
                double slotOffset = chartStartX + i * slotWidth + slotPadding / 2;

                // Ensure bar doesn't exceed container bounds
                if (slotOffset + barWidth > chartWidth)
                {
                    barWidth = Math.Max(2, chartWidth - slotOffset - rightPadding);
                }

                // Glass treatment: translucent fill + luminous top edge in the category color
                // Stage 5 (F28): the legacy code built these with `new Color(c.R, c.G, c.B, a)`.
                // MAUI's Microsoft.Maui.Graphics.Color has no R/G/B/A members (the public fields
                // are Red/Green/Blue/Alpha, all Single) and its 4-arg constructor takes floats, so
                // the double literals would not bind either. WithAlpha(Single) is the same operation
                // - same RGB, new alpha - so the rendered colors are unchanged.
                var bar = new BoxView
                {
                    Color = barColor.WithAlpha(0.28f),
                    WidthRequest = barWidth,
                    HeightRequest = barHeight,
                    CornerRadius = 2
                };

                AbsoluteLayout.SetLayoutBounds(bar, new Rect(
                    slotOffset,
                    topPadding + drawableHeight - barHeight,
                    barWidth,
                    barHeight));
                AbsoluteLayout.SetLayoutFlags(bar, AbsoluteLayoutFlags.None);
                chartContainer.Children.Add(bar);

                var barEdge = new BoxView
                {
                    Color = barColor.WithAlpha(0.85f),
                    WidthRequest = barWidth,
                    HeightRequest = 2,
                    CornerRadius = 1
                };

                AbsoluteLayout.SetLayoutBounds(barEdge, new Rect(
                    slotOffset,
                    topPadding + drawableHeight - barHeight,
                    barWidth,
                    2));
                AbsoluteLayout.SetLayoutFlags(barEdge, AbsoluteLayoutFlags.None);
                chartContainer.Children.Add(barEdge);

                // Show price label above taller bars
                if (barHeight >= 18 && slotWidth >= 12)
                {
                    double priceFont = slotWidth >= 16 ? 9 : 8;
                    var priceLabel = new Label
                    {
                        Text = $"{price:0.00}",
                        FontSize = priceFont,
                        HorizontalTextAlignment = TextAlignment.Center,
                        TextColor = primaryTextColor,
                        FontAttributes = FontAttributes.Bold
                    };

                    // Two-decimal labels are wider than the bar; centre them over the
                    // whole slot (the bar is slot-centred) so the extra digit is not clipped.
                    AbsoluteLayout.SetLayoutBounds(priceLabel, new Rect(
                        chartStartX + i * slotWidth,
                        topPadding + drawableHeight - barHeight - 14,
                        slotWidth,
                        12));
                    AbsoluteLayout.SetLayoutFlags(priceLabel, AbsoluteLayoutFlags.None);
                    chartContainer.Children.Add(priceLabel);
                }

                // Time labels at bottom
                DateTime itemTime = (DateTime)priceList[i].date;
                string timeText = string.Empty;

                // For 15-minute intervals, show time in HH:mm format for selected entries
                // For hourly intervals, show hour only
                if (priceList.Count > 50) // 15-minute intervals (96 entries)
                {
                    // Show labels every 2 or 4 hours depending on space
                    if (slotWidth >= 14 && itemTime.Minute == 0 && itemTime.Hour % 2 == 0)
                    {
                        timeText = itemTime.ToString("HH:mm");
                    }
                    else if (slotWidth >= 8 && itemTime.Minute == 0 && itemTime.Hour % 4 == 0)
                    {
                        timeText = itemTime.ToString("HH:mm");
                    }
                }
                else // Hourly intervals (24 entries)
                {
                    int hour = itemTime.Hour;
                    // Show all hours if space allows, otherwise show every 2nd or 3rd
                    if (slotWidth >= 14)
                    {
                        timeText = hour.ToString();
                    }
                    else if (slotWidth >= 10 && i % 2 == 0)
                    {
                        timeText = hour.ToString();
                    }
                    else if (slotWidth >= 6 && i % 3 == 0)
                    {
                        timeText = hour.ToString();
                    }
                }

                if (!string.IsNullOrEmpty(timeText))
                {
                    var timeLabel = new Label
                    {
                        Text = timeText,
                        FontSize = slotWidth >= 14 ? 10 : 9,
                        HorizontalTextAlignment = TextAlignment.Center,
                        TextColor = secondaryTextColor
                    };

                    AbsoluteLayout.SetLayoutBounds(timeLabel, new Rect(
                        slotOffset - slotPadding / 2,
                        topPadding + drawableHeight + 4,
                        slotWidth,
                        14));
                    AbsoluteLayout.SetLayoutFlags(timeLabel, AbsoluteLayoutFlags.None);
                    chartContainer.Children.Add(timeLabel);
                }
            }

            // Unit label in top-left corner
            var unitLabel = new Label
            {
                Text = "c/kWh",
                FontSize = 9,
                TextColor = secondaryTextColor,
                HorizontalTextAlignment = TextAlignment.Start,
                VerticalTextAlignment = TextAlignment.Start
            };
            AbsoluteLayout.SetLayoutBounds(unitLabel, new Rect(2, 2, axisLabelWidth - 4, 16));
            AbsoluteLayout.SetLayoutFlags(unitLabel, AbsoluteLayoutFlags.None);
            chartContainer.Children.Add(unitLabel);

            void AddYAxisLabel(double value, Rect bounds)
            {
                var label = new Label
                {
                    Text = $"{value:0.00}",
                    FontSize = 9,
                    TextColor = axisTickColor,
                    HorizontalTextAlignment = TextAlignment.End,
                    VerticalTextAlignment = TextAlignment.Center
                };
                AbsoluteLayout.SetLayoutBounds(label, bounds);
                AbsoluteLayout.SetLayoutFlags(label, AbsoluteLayoutFlags.None);
                chartContainer.Children.Add(label);
            }

            void AddHorizontalGuide(double y, double width, Color color, double thickness = 1, double opacity = 0.25)
            {
                var line = new BoxView
                {
                    Color = color,
                    Opacity = opacity,
                    HeightRequest = thickness
                };
                // Ensure guide line stays within bounds
                AbsoluteLayout.SetLayoutBounds(line, new Rect(chartStartX, y, width, thickness));
                AbsoluteLayout.SetLayoutFlags(line, AbsoluteLayoutFlags.None);
                chartContainer.Children.Add(line);
            }
        }

        // Tercile-based categorization: sort the day's prices, split into thirds;
        // each price is colored by which third it falls in (Aurora semantic colors).
        private static (double lowBound, double midBound) GetTercileBounds(List<double> sortedValues)
        {
            int n = sortedValues.Count;
            if (n == 0)
                return (0, 0);

            double lowBound = sortedValues[Math.Max(0, (int)Math.Ceiling(n / 3.0) - 1)];
            double midBound = sortedValues[Math.Max(0, (int)Math.Ceiling(n * 2 / 3.0) - 1)];
            return (lowBound, midBound);
        }

        private Color GetPriceColor(double price, double lowBound, double midBound)
        {
            if (price <= lowBound)
                return Color.FromArgb("#34D399"); // Mint (cheapest tercile)
            if (price <= midBound)
                return Color.FromArgb("#FBBF24"); // Amber (middle tercile)
            return Color.FromArgb("#FB7185");     // Rose (most expensive tercile)
        }
    }
}
