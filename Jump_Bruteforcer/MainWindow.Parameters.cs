using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer;

public partial class MainWindow
{
    private bool syncingParameters, editingParameters;
    private TextBox? invalidParameter, lastParameter;

    private void InitializeParameters()
    {
        foreach (var field in new[] { TotalLimit, PassLimit, FirstYScale, FirstVScale, FirstWeight,
                                     RetryYScale, RetryVScale, RetryWeight, RouteCount })
        {
            field.TextChanged += (_, _) => EditParameters();
            field.GotKeyboardFocus += (_, _) => lastParameter = field;
        }
        Slots.SelectionChanged += (_, _) => EditParameters();
        AutomaticGrid.Click += (_, _) =>
        {
            RetryYScale.IsEnabled = RetryVScale.IsEnabled = AutomaticGrid.IsChecked != true;
            EditParameters();
            if (AutomaticGrid.IsChecked == true && invalidParameter == null) SyncParameters();
        };
    }

    private void SelectTab(object sender, RoutedEventArgs e)
    {
        if (!ParametersValid())
        {
            TuningTab.IsChecked = true;
            return;
        }
        bool tuning = sender == TuningTab;
        SettingsScroll.Visibility = tuning ? Visibility.Collapsed : Visibility.Visible;
        TuningScroll.Visibility = tuning ? Visibility.Visible : Visibility.Collapsed;
        ResetOptions.Content = tuning ? "Defaults" : "Reset";
        ResetOptions.ToolTip = tuning ? "Restore numeric defaults for all strategies. Keep the current options."
                                      : "Restore the Standard preset. Keep the route.";
    }

    private void ChoosePasses(object sender, RoutedEventArgs e)
    {
        if (sender == MultiPass) search.RetryMultiState = true;
        else if (sender == PrecisionPass) search.RetryPrecision = true;
        else NoRetry_Click(sender, e);
        RefreshSetup();
    }

    // Text edits update the solver immediately, but typing "1.5M" must not
    // replace the field or move the caret while the user is still editing.
    private void SyncParameters()
    {
        if (editingParameters || syncingParameters) return;
        syncingParameters = true;
        try
        {
            MarkError(null);
            var s = search;
            var t = s.Tuning;
            bool multi = s.RetryMultiState, retry = multi || s.RetryPrecision;
            bool automatic = multi && t.Multi == null;
            SinglePass.IsChecked = !retry;
            PrecisionPass.IsChecked = s.RetryPrecision;
            MultiPass.IsChecked = multi;
            MultiPass.ToolTip = MultiRetry.ToolTip;
            PassChoices.IsEnabled = GridFields.IsEnabled = BudgetFields.IsEnabled = !s.UseLayeredBfs;
            FirstBudgetPanel.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
            SlotPanel.Visibility = AutomaticGrid.Visibility = multi ? Visibility.Visible : Visibility.Collapsed;
            AutomaticGrid.IsChecked = automatic;
            RetryYScale.IsEnabled = RetryVScale.IsEnabled = retry && !automatic;
            RetryWeight.IsEnabled = retry;
            RetryYScale.ToolTip = RetryVScale.ToolTip = !retry ? "Select Fine retry or Multi-state to edit the retry grid."
                : automatic ? "Turn off Auto retry grid to set the scales." : "Larger scales retain finer differences.";
            FirstWeight.ToolTip = RetryWeight.ToolTip = "Higher weights favor moving toward the goal. The route may be longer.";
            TotalLimit.Text = SearchSetup.EditCount(s.StateLimit ?? 0);
            PassLimit.Text = SearchSetup.EditCount(s.FirstLimit);
            FirstYScale.Text = t.Primary.Y.ToString();
            FirstVScale.Text = t.Primary.VY.ToString();
            FirstWeight.Text = t.Weight.ToString();
            RetryYScale.Text = retry ? s.RetryGrid.Y.ToString() : "—";
            RetryVScale.Text = retry ? s.RetryGrid.VY.ToString() : "—";
            RetryWeight.Text = retry ? (multi ? t.MultiWeight : t.PrecisionWeight).ToString() : "—";
            Slots.SelectedIndex = t.Slots == 4 ? 2 : t.Slots == 2 ? 1 : 0;
            RouteCount.Text = t.Routes.ToString();
            BudgetHint.Text = s.UseLayeredBfs ? "Turn off Minimize frames to tune A* passes." :
                !retry ? "0 means unlimited. Enter a count, 500k or 1.5M." :
                multi ? "Both passes share the total. Enter a count, 500k or 1.5M." :
                "Set the first limit to 0 to retry only on exhaustion.";
            CandidateHint.Text = multi ? "Collecting routes turns off multi-state retry." :
                "Choose 2–64 routes. Each extra search takes time.";
        }
        finally { syncingParameters = false; }
    }

    private void MarkError(TextBox? field, string? message = null)
    {
        invalidParameter?.ClearValue(Control.BorderBrushProperty);
        invalidParameter = field;
        ParameterError.Visibility = field == null ? Visibility.Collapsed : Visibility.Visible;
        ParameterError.Text = message ?? "";
        if (field != null) field.BorderBrush = (Brush)FindResource("ErrorColor");
    }

    private bool ParametersValid()
    {
        if (invalidParameter == null) return true;
        invalidParameter.BringIntoView();
        invalidParameter.Focus();
        return false;
    }

    private void EditParameters()
    {
        if (syncingParameters || editingParameters || !TuningScroll.IsVisible) return;
        MarkError(null);
        var t = search.Tuning;
        int Read(TextBox field, int low, int high, string label, bool count = false)
        {
            if (SearchSetup.TryNumber(field.Text, count, out int n) && n >= low && n <= high) return n;
            if (invalidParameter == null)
                MarkError(field, $"{label} must be a whole number from {low:N0} to {high:N0}.");
            return low;
        }

        if (!search.UseLayeredBfs)
        {
            bool multi = search.RetryMultiState, retry = multi || search.RetryPrecision;
            int total = Read(TotalLimit, multi ? 2 : retry ? 1 : 0, int.MaxValue, "Total states", true);
            t = t with
            {
                Primary = new(Read(FirstYScale, 1, 1000, "Y scale"), Read(FirstVScale, 1, 1000, "VY scale")),
                Weight = Read(FirstWeight, 1, 100, "Weight")
            };
            if (retry)
            {
                int first = Read(PassLimit, multi ? 1 : 0, int.MaxValue, "First pass", true);
                if (invalidParameter == null && first >= total)
                    MarkError(PassLimit, "First pass limit must be smaller than total states.");
                int weight = Read(RetryWeight, 1, 100, "Retry weight");
                StateGrid grid = multi && AutomaticGrid.IsChecked == true ? default :
                    new(Read(RetryYScale, 1, 1000, "Retry Y scale"), Read(RetryVScale, 1, 1000, "Retry VY scale"));
                t = multi ? t with
                {
                    MultiLimit = total, MultiFirst = first, MultiWeight = weight,
                    Multi = AutomaticGrid.IsChecked == true ? null : grid,
                    Slots = 1 << Slots.SelectedIndex
                } : t with { PrecisionLimit = total, PrecisionFirst = first, PrecisionWeight = weight, Precision = grid };
            }
            else t = t with { SingleLimit = total };
        }
        if (search.CollectEqualSolutions) t = t with { Routes = Read(RouteCount, 2, 64, "Route count") };
        if (invalidParameter != null) return;
        editingParameters = true;
        try { search.Tuning = t; }
        finally { editingParameters = false; }
    }
}
