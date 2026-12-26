using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace RFiDGear.Builder.App;

public partial class ProfileEditorWindow
{
    // Detail forms apply to the in-memory draft explicitly. Do not let a row change,
    // a different tab or Save silently drop a change still present only in a control.
    private GroupBox? pendingInputs;

    private void TrackInputForms()
    {
        foreach (var form in new[] { VariableInputs, ApplicationInputs, FileInputs, RecipeInputs })
        {
            form.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(InputChanged));
            form.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler(InputChanged));
            form.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(InputChanged));
            form.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(InputChanged));
        }
        UpdateInputState();
    }

    private void InputChanged(object sender, RoutedEventArgs e)
    {
        if (loading || pendingInputs is not null || sender is not GroupBox { IsEnabled: true } form ||
            e.OriginalSource is not (TextBox or ComboBox or CheckBox)) return;
        pendingInputs = form;
        UpdateInputState();
    }

    private void LoadInputs(Action display)
    {
        var wasLoading = loading;
        loading = true;
        try { display(); }
        finally { loading = wasLoading; }
        if (!loading) UpdateInputState();
    }

    private void UpdateInputState()
    {
        var free = pendingInputs is null;
        VariableTab.IsEnabled = free || pendingInputs == VariableInputs;
        ApplicationTab.IsEnabled = free || pendingInputs == ApplicationInputs || pendingInputs == FileInputs;
        RecipeTab.IsEnabled = free || pendingInputs == RecipeInputs;
        VariableList.IsEnabled = ApplicationsGrid.IsEnabled = ApplicationActions.IsEnabled =
            FilesGrid.IsEnabled = FileActions.IsEnabled = RecipeList.IsEnabled = free;
        VariableInputs.IsEnabled = selectedVariable is not null && (free || pendingInputs == VariableInputs);
        ApplicationInputs.IsEnabled = selectedApplication is not null && (free || pendingInputs == ApplicationInputs);
        FileInputs.IsEnabled = selectedFile is not null && (free || pendingInputs == FileInputs);
        RecipeInputs.IsEnabled = selectedRecipe is not null && (free || pendingInputs == RecipeInputs);
        SaveProfileButton.IsEnabled = ValidateProfileButton.IsEnabled = free;
        PendingInputNotice.Visibility = free ? Visibility.Collapsed : Visibility.Visible;
        if (free) return;
        var action = pendingInputs == VariableInputs ? "Variable übernehmen" :
            pendingInputs == ApplicationInputs ? "Application übernehmen" :
            pendingInputs == FileInputs ? "Datei übernehmen" : "Baustein übernehmen";
        PendingInputText.Text = $"Änderung noch offen. Wählen Sie „{action}“ oder setzen Sie die Eingaben zurück.";
    }

    private void FinishInput()
    {
        pendingInputs = null;
        UpdateInputState();
    }

    private void DiscardInput_Click(object sender, RoutedEventArgs e)
    {
        if (pendingInputs == VariableInputs) LoadInputs(DisplayVariable);
        else if (pendingInputs == ApplicationInputs) LoadInputs(DisplayApplication);
        else if (pendingInputs == FileInputs) LoadInputs(DisplayFile);
        else if (pendingInputs == RecipeInputs) LoadInputs(DisplayRecipe);
        FinishInput();
    }

    private void LengthRule_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (RangeLengthFields is null) return;
        var rule = ComboOrDefault(VariableLengthRule, "exact");
        ExactLengthFields.Visibility = rule == "exact" ? Visibility.Visible : Visibility.Collapsed;
        AllowedLengthFields.Visibility = rule == "list" ? Visibility.Visible : Visibility.Collapsed;
        RangeLengthFields.Visibility = rule == "range" ? Visibility.Visible : Visibility.Collapsed;
    }
}
