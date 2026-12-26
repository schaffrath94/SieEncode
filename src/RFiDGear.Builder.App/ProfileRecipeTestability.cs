using System.Windows;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public partial class ProfileEditorWindow
{
    internal static void VerifyDigitRecipe(ProfileStore store)
    {
        var source = new ProfileEditingService().CreateBase();
        source.Variables.Add(new VariableDefinition
        {
            Id = "serial", Label = "Test", Type = "digits", Scope = "card", Required = true,
            MinLength = 1, MaxLength = 4, Default = "42"
        });
        source.Applications.Add(new ApplicationDefinition
        {
            Id = "F00001", Name = "Test", KeyType = "DF_KEY_AES", KeyCount = 1,
            TransportKeySettings = "0F", ProductiveKeySettings = "0F", ChangeKeyMode = "ChangeKeyUsingMK",
            Files = [new FileDefinition
            {
                Id = 0, Name = "Test", Type = "StdDataFile", Size = 4, Communication = "CM_ENCRYPT",
                Coding = new CodingDefinition
                {
                    Output = "synthetic.hex",
                    Recipe = [new RecipeStep { Op = "asciiDigits", Source = "serial", Width = 4, PadLeft = "30" }]
                }
            }]
        });
        var window = new ProfileEditorWindow(source, store, isNew: true);
        try
        {
            window.RecipeGrid.SelectedIndex = 0;
            if (window.RecipePadLeft.Text != "30" || !window.RecipePadLeft.IsEnabled || window.RecipePadRight.IsEnabled ||
                !window.RecipeBytePreview.Text.Contains("|0042|"))
                throw new InvalidOperationException("ASCII-Rezept wurde falsch in die Profilvorschau geladen.");
            window.RecipePadLeft.Text = "39";
            window.ApplyRecipe_Click(window, new RoutedEventArgs());
            if (window.selectedRecipe?.PadLeft != "39" || !window.RecipeBytePreview.Text.Contains("|9942|"))
                throw new InvalidOperationException("Der Profileditor verwirft die gewählte ASCII-Füllziffer.");
            window.RecipePadLeft.Text = "0";
            window.ApplyRecipe_Click(window, new RoutedEventArgs());
            if (window.selectedRecipe?.PadLeft != "0" || !window.RecipeBytePreview.Text.Contains("|0042|"))
                throw new InvalidOperationException("Eine einzelne Füllziffer bleibt im Profileditor nicht erhalten.");
        }
        finally
        {
            window.dirty = false;
            window.Close();
        }
    }
}
