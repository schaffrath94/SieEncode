using System.IO;
using System.Windows;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // Saving a key-free definition does not save generated or manually edited keys.
    private bool editorKeysModified;
    private bool editorStartedWithoutFile;
    private bool IsNewKeyDraft(bool vaultExists) =>
        editorStartedWithoutFile && !editorVaultRevision.Exists && !vaultExists && !IsEditorGroupVault;
    private bool HasUnsavedEditorKeys => editorKeysModified && !editorKeysPersisted && editorProject is not null;
    private FrameworkElement? editorStepTarget;

    private void ResetEditorKeyChoices()
    {
        EditorLibraryCard.Visibility = EditorIndependentCard.Visibility = Visibility.Collapsed;
        EditorChooseLibraryButton.IsEnabled = false;
        EditorInitialKeySection.Visibility = EditorReferenceDetails.Visibility = Visibility.Collapsed;
        EditorReferenceDetails.IsExpanded = false;
        EditorReferenceSummary.Clear();
        EditorKeyGuidance.Text = "Öffnen oder erstellen Sie zuerst ein Projekt.";
        EditorGoToStep.Visibility = Visibility.Collapsed;
        editorStepTarget = null;
    }

    private FrameworkElement InvalidProjectField() => string.IsNullOrWhiteSpace(EditorProjectName.Text)
        ? EditorProjectName : EditorValuesSection;

    private void GuideEditorTo(FrameworkElement section)
    {
        editorStepTarget = section;
        EditorGoToStep.Content = section == EditorProjectName ? "Zum Projektnamen" :
            section == EditorProfilesSection ? "Zu den Profilen" :
            section == EditorValuesSection ? "Zu den Projektdaten" :
            section == EditorKeySection ? "Zu den Schlüsseln" : "Zum Speichern und Prüfen";
        EditorGoToStep.Visibility = Visibility.Visible;
    }

    private void EditorGoToStep_Click(object sender, RoutedEventArgs e)
    {
        if (editorStepTarget is not { } target) return;
        // Scroll to the section heading even if the whole section is taller than the viewport.
        PageEditor.UpdateLayout();
        var top = target.TranslatePoint(new Point(0, 0), PageEditor).Y;
        PageEditor.ScrollToVerticalOffset(Math.Max(0, PageEditor.VerticalOffset + top - 8));
        if (target == EditorProjectName) EditorProjectName.Focus();
    }

    private void ShowEditorKeyChoices(ProjectKeyLibrarySelection? binding, bool vaultExists)
    {
        var bound = binding is not null;
        var independent = IsEditorGroupVault || editorVaultRevision.Exists || vaultExists;
        EditorLibraryCard.Visibility = !independent || bound ? Visibility.Visible : Visibility.Collapsed;
        EditorChooseLibraryButton.IsEnabled = !independent && !editorGroupRecovery;
        EditorChooseLibraryButton.Content = bound ? "Bibliotheksschlüssel zuordnen" : "Schlüssel aus Bibliothek wählen";
        EditorIndependentCard.Visibility = bound || editorGroupRecovery || vaultExists && editorVaultPayload is null
            ? Visibility.Collapsed : Visibility.Visible;
        EditorIndependentHint.Text = independent
            ? "Nur für einen bewussten Schlüsselwechsel. Vorhandene Schlüssel zuerst über den Vault laden."
            : "Für einen eigenen Bestand. Neue Zielschlüssel anschließend im persönlichen Vault oder im Gruppen-Vault sichern.";
        EditorLibraryHint.Text = bound
            ? "Eine neue Bibliotheksversion ändert dieses Projekt erst, wenn Sie die Zuordnung ändern und speichern."
            : "Für vorhandene Schlüssel Ihres Teams. Sie wählen den genauen Kunden und die Version je Platz.";
        EditorInitialKeySection.Visibility = !bound && editorVaultPayload is not null ? Visibility.Visible : Visibility.Collapsed;
        EditorProductiveKeyDetails.Visibility = bound ? Visibility.Collapsed : Visibility.Visible;
        EditorReferenceDetails.Visibility = bound ? Visibility.Visible : Visibility.Collapsed;
        EditorSaveButton.Content = bound ? "Projekt speichern" : "Zwischenspeichern";
        EditorBuildButton.Content = bound ? "Projekt sicher prüfen" : "Projekt speichern, prüfen und bauen";
        if (binding is not null)
        {
            EditorReferenceSummary.Text = $"Bibliothek {binding.LibraryId:D}\n" + string.Join("\n", binding.Bindings
                .OrderBy(item => item.Slot, StringComparer.Ordinal)
                .Select(item => $"{KeyLibraryAssignmentWindow.DescribeSlot(item.Slot)} · Version {item.Key.Version}\n" +
                    $"Kunde {item.CustomerId ?? binding.CustomerId:D} · Schlüssel {item.Key.KeyId:D}"));
            return;
        }
        EditorKeyGuidance.Text = editorGroupRecovery ? "Recovery-Zugang zur Prüfung. Für den Build den normalen Gruppenzugang verwenden." :
            HasUnsavedEditorKeys ? "Ihre Schlüsseländerungen sind noch nicht im Vault gesichert." :
            vaultExists ? editorVaultVerified ? "Sie verwenden den vorhandenen Projekt-Vault." : "Entsperren Sie den vorhandenen Vault." :
            independent ? "Der zugehörige Vault fehlt. Bitte den ursprünglichen Stand prüfen." :
            "Woher kommen die Schlüssel für dieses Projekt?";
    }

    private void ChooseLibrary_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            RequireLibraryDraft();
            if (HasUnsavedEditorKeys && MessageBox.Show(this,
                "Wenn Sie die Bibliothekszuordnung übernehmen, gehen die bisherigen ungesicherten Schlüssel dieses Entwurfs verloren. Eine gespeicherte Projektdatei enthält diese Werte nicht. Zur Auswahl wechseln?",
                "Schlüsselquelle wechseln", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            CaptureEditorControls();
            var dialog = new KeyLibraryAssignmentWindow(this, editorProject!, editorLibrary!, localGroupTrustDirectory,
                ProjectLibrarySources, listPersonalIdentities);
            if (dialog.ShowDialog() != true)
            {
                if (dialog.SetupRequested)
                {
                    ShowPersonalAccess();
                    SetStatus("Zugang und Bestand über „Schlüsselbibliothek öffnen“ prüfen. Mit „← Zurück“ zum Entwurf.");
                }
                return;
            }
            ApplyLibraryChoice(dialog);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private static void RequireNoProjectVault(string source)
    {
        if (ConcurrentFileWriter.Capture(ProjectKeyVault.GetPath(source)).Exists)
            throw new InvalidOperationException("Hier existiert bereits ein Projekt-Vault. Verwenden Sie für die Bibliothek einen eigenen Projektpfad.");
    }

    private void RequireLibraryDraft()
    {
        if (editorProject is null || editorLibrary is null)
            throw new InvalidOperationException("Kein Projekt geöffnet.");
        if (IsEditorGroupVault || editorGroupRecovery || editorVaultRevision.Exists)
            throw new InvalidOperationException("Dieses Projekt verwendet einen eigenen Vault. Für die Bibliothek einen neuen Entwurf anlegen.");
        if (string.IsNullOrWhiteSpace(editorSourcePath)) return;
        if (ConcurrentFileWriter.Capture(editorSourcePath) != editorProjectRevision)
            throw new ConcurrentFileChangeException(editorSourcePath);
        RequireNoProjectVault(editorSourcePath);
    }

    private void ApplyLibraryChoice(KeyLibraryAssignmentWindow dialog)
    {
        if (dialog.DialogResult != true || dialog.SelectedCatalog is null || dialog.SelectedBindings is null)
            throw new InvalidOperationException("Bitte zuerst alle Plätze prüfen und die Zuordnung übernehmen.");
        RequireLibraryDraft();
        var bound = ProjectKeyLibraryResolution.Bind(editorProject!, editorLibrary!,
            dialog.SelectedCatalog, dialog.SelectedCustomerId, dialog.SelectedBindings);
        // Keep the revisions of the original draft. Rebinding in memory must not adopt a newer
        // on-disk revision read by LoadEditor, even if a writer arrives during this refresh.
        var sourceRevision = editorProjectRevision;
        var vaultRevision = editorVaultRevision;
        LoadEditor(bound, editorSourcePath);
        editorProjectRevision = sourceRevision;
        editorVaultRevision = vaultRevision;
        SetEditorDirty(true);
        EditorValidation.Text = "Zuordnung im Entwurf übernommen. „Projekt speichern“ sichert die Verweise. „Projekt sicher prüfen“ speichert und prüft den Zugriff.";
        SetStatus("Bibliotheksversionen zugeordnet. Die Projektdatei ist noch unverändert.");
    }
}
