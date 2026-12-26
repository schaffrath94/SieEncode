using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private void VerifyProfileVariants(string root, List<string> checks)
    {
        static void Check(bool success, string reason)
        {
            if (!success) throw new InvalidOperationException("Profilwahl · " + reason);
        }

        var screen = App.CreateIsolatedTestWindow("Home", root, () => []);
        screen.Owner = this;
        screen.ShowActivated = screen.ShowInTaskbar = false;
        screen.Opacity = 0;
        screen.Width = 1080;
        screen.Height = 720;
        var editing = new ProfileEditingService();
        try
        {
            screen.Show();
            screen.UpdateLayout();
            var newProject = ActionFor(screen.PageHome, "Neues Projekt");
            var store = screen.profileStore;
            screen.profileStore = new ProfileStore(Path.Combine(root, "empty"), Path.Combine(root, "empty", "customer"));
            screen.LoadProfiles();
            TeamUi.Click(newProject);
            Check(screen.currentPage == "Settings" && screen.PageSettings.SelectedItem == screen.WorkplaceTab &&
                screen.editorProject is null, "Ohne Grundprofil fehlt der Weg zum gemeinsamen Ordner.");
            screen.ExpertModeToggle.IsChecked = true;
            screen.Navigate("Home");
            TeamUi.Click(newProject);
            Check(screen.currentPage == "Profiles" && screen.ProfileCreationTools.IsExpanded &&
                !screen.ProfileStartButton.IsEnabled, "Anlegen und Importieren bei leerer Bibliothek nicht erreichbar.");
            checks.Add("Profilwahl · Leere Bibliothek führt zum Profilordner oder in der erweiterten Ansicht direkt zum Import.");

            screen.profileStore = store;
            var first = Variant("Kurz", 4, "F00001", "0F");
            var second = Variant("Lang", 7, "F00002", "03");
            var extra = editing.CreateCustomer();
            extra.Profile.Id = "Zusatz";
            extra.Profile.Name = "Testbereich";
            extra.Variables.Add(new() { Id = "building", Label = "Gebäude", Scope = "project", Type = "text", Length = 2 });
            var conflict = editing.Clone(extra);
            conflict.Profile.Id = "Konflikt";
            conflict.Profile.Name = "Testbereich mit Konflikt";
            conflict.Applications.Add(editing.Clone(second).Applications[0]);
            conflict.Variables.Add(editing.Clone(second).Variables[0]);
            var firstPath = store.SaveBase(first, FileRevision.Missing);
            var secondPath = store.SaveBase(second, FileRevision.Missing);
            store.SaveCustomer(extra, FileRevision.Missing);
            store.SaveCustomer(conflict, FileRevision.Missing);
            var sourceRevision = ConcurrentFileWriter.Capture(secondPath);
            screen.ProfileCreationTools.IsExpanded = false;
            screen.LoadProfiles();
            screen.ProfileFilter.SelectedIndex = 1;
            screen.ProfileSearch.Text = "ausweis 7 Ziffern";
            Check(screen.ProfilesGrid.Items.Count == 1 && !screen.ProfileStartButton.IsEnabled,
                "Der Filter hat eine Variante vorausgewählt oder Eingabelängen übergangen.");
            screen.ProfilesGrid.SelectedIndex = 0;
            var selected = (ProfileListRow)screen.ProfilesGrid.SelectedItem;
            Check(selected.Id == second.Profile.Id && screen.ProfileEditButton.IsEnabled &&
                screen.ProfileHistoryButton.IsEnabled && screen.ProfileStartButton.IsEnabled &&
                Equals(screen.ProfileDuplicateButton.Content, "Neue Variante erstellen") &&
                !selected.Requirements.Contains("QVZT") && !selected.Matches("QVZT") && selected.Matches("Übung"),
                "Verwaltete Variante, Eingabevorschau oder Suche falsch.");
            screen.ProfileSearch.Clear();
            screen.UpdateLayout();
            Inspect<ProfileEditorWindow>(screen.ProfileDuplicateButton, dialog =>
            {
                dialog.RunSelfTest();
                dialog.VariableLength.Text = "5";
                try
                {
                    Check(!dialog.SaveProfileButton.IsEnabled && !dialog.VariablesGrid.IsEnabled && dialog.DiscardInputButton.IsVisible,
                        "Nicht übernommene Eingaben können beim Speichern verloren gehen.");
                }
                finally { TeamUi.Click(dialog.DiscardInputButton); }
                Check(dialog.SaveProfileButton.IsEnabled && dialog.VariableLength.Text == "7", "Rücksetzen des Eingabefelds fehlgeschlagen.");
                dialog.Width = dialog.MinWidth;
                dialog.Height = dialog.MinHeight;
                dialog.UpdateLayout();
                Check(dialog.ApplyVariableButton.IsVisible && dialog.ApplyVariableButton.ActualHeight > 30 && dialog.SaveProfileButton.IsVisible,
                    "Variable übernehmen oder Speichern bei Mindestgröße nicht erreichbar.");
                Check(dialog.ProfileId.Text == "Lang-Variante" && !dialog.ProfileId.IsReadOnly &&
                    dialog.EditorHeading.Text == "Neue Grundprofilvariante", "Falsche Variante im Profil-Editor.");
            });
            Check(ConcurrentFileWriter.Capture(secondPath) == sourceRevision && store.Load().Profiles.Count == 5,
                "Abgebrochene Kopie hat die Profilbibliothek verändert.");
            screen.ProfileFilter.SelectedIndex = 2;
            Check(screen.ProfilesGrid.Items.Count == 2 && screen.ProfilesGrid.SelectedItem is null &&
                !screen.ProfileStartButton.IsEnabled && !screen.ProfileEditButton.IsEnabled,
                "Verdeckte Auswahl bleibt nach Artwechsel aktiv.");
            screen.ProfilesGrid.SelectedIndex = 0;
            Check(!screen.ProfileStartButton.IsVisible && Equals(screen.ProfileDuplicateButton.Content, "Zusatzprofil duplizieren") &&
                screen.ProfileHistoryButton.IsEnabled, "Aktionen für Zusatzprofil falsch.");
            screen.LoadProfiles("SYNTHETIC-MODULAR-2.0");
            Check(!screen.ProfileEditButton.IsEnabled && !screen.ProfileHistoryButton.IsEnabled &&
                screen.ProfileDuplicateButton.IsEnabled, "Schreibgeschützte Vorlage ist bearbeitbar oder nicht kopierbar.");
            checks.Add("Profilwahl · Suche, Profilart, passende Aktionen, schreibgeschützte Vorlage und Abbruch einer Variantenkopie.");

            screen.Navigate("Home");
            screen.ExpertModeToggle.IsChecked = false;
            Inspect<ProfileVariantWindow>(newProject, dialog =>
            {
                Check(dialog.VariantGrid.Items.Count == 3 && dialog.VariantGrid.SelectedItem is null && !dialog.VariantStart.IsEnabled,
                    "Unbeabsichtigte Vorauswahl oder Zusatzprofil in der Grundprofilwahl.");
                dialog.VariantSearch.Text = "Lang";
                Check(dialog.VariantGrid.Items.Count == 1 && !dialog.VariantStart.IsEnabled, "Ein einzelner Treffer ist keine Bestätigung.");
                dialog.VariantGrid.SelectedIndex = 0;
                dialog.VariantSearch.Text = "kein Treffer";
                Check(dialog.VariantGrid.Items.Count == 0 && !dialog.VariantStart.IsEnabled &&
                    !dialog.VariantInputs.Text.Any(), "Verdeckte Variante bleibt aktiv.");
                dialog.VariantSearch.Clear();
                Check(dialog.VariantGrid.SelectedItem is null, "Filterwechsel reaktiviert eine verborgene Variante.");
                dialog.VariantGrid.SelectedItem = dialog.VariantGrid.Items.Cast<ProfileListRow>().Single(r => r.Id == "Lang");
                Check(dialog.VariantStart.IsEnabled && dialog.VariantHeading.Text.Contains("Lang") &&
                    dialog.VariantInputs.Text.Contains("7 Ziffern") && dialog.VariantInputs.Text.Contains("Standort") &&
                    !dialog.VariantInputs.Text.Contains("QVZT"), "Eingaben der gleichnamigen Variante verwechselt.");
                dialog.Width = dialog.MinWidth;
                dialog.Height = dialog.MinHeight;
                dialog.UpdateLayout();
                dialog.VariantGrid.ScrollIntoView(dialog.VariantGrid.SelectedItem);
                dialog.UpdateLayout();
                Check(dialog.VariantStart.IsVisible && dialog.VariantGrid.ActualHeight > 70 &&
                    dialog.VariantPreview.ActualHeight > 70, "Auswahl bei Mindestgröße nicht bedienbar.");
                TeamUi.Click(dialog.VariantStart);
            });
            var project = screen.editorProject!;
            Check(screen.currentPage == "Editor" && project.Profiles.Base == "Lang" && project.Productive.PiccKeySettings == "03" &&
                ProfileBindingService.Evaluate(project, screen.editorLibrary!).Single().IsMatch &&
                screen.EditorVariantPreview.Text.Contains("7 Ziffern") && screen.EditorBaseProfile.Text.Contains("Lang"),
                "Falsche Variante, Bindung oder PICC-Vorgabe im Projekt.");
            checks.Add("Profilwahl · Gleichnamige Grundprofile, leere Trefferliste, Mindestgröße und expliziter Projektstart mit passender Bindung.");

            screen.EditorProjectName.Text = "Entwurf A";
            screen.editorValues.Single().Value = "WEST";
            screen.Navigate("Home");
            Inspect<ProfileVariantWindow>(newProject, dialog => dialog.DialogResult = false);
            Check(screen.editorProject == project && screen.editorDirty && screen.EditorProjectName.Text == "Entwurf A" &&
                project.Values["place"] == "WEST", "Abbruch hat den bisherigen Entwurf verändert.");
            screen.Navigate("Editor");
            ProfileChoice Extra(string id) => screen.EditorCustomerProfiles.Items.Cast<ProfileChoice>().Single(item => item.Id == id);
            screen.EditorCustomerProfiles.SelectedItems.Add(Extra("Konflikt"));
            Check(screen.EditorProfileConflict.Visibility == Visibility.Visible && project.Profiles.Customers.Count == 0 &&
                screen.EditorCustomerProfiles.SelectedItems.Count == 0 && project.Values["place"] == "WEST" &&
                ProfileBindingService.Evaluate(project, screen.editorLibrary!).Single().IsMatch, "Konflikt hat den bisherigen Entwurf überschrieben.");
            screen.EditorCustomerProfiles.SelectedItems.Add(Extra("Zusatz"));
            Check(screen.EditorProfileConflict.Visibility == Visibility.Collapsed && project.Profiles.Customers.SequenceEqual(["Zusatz"]) &&
                screen.editorValues.Count == 2 && screen.EditorBindProfilesButton.IsEnabled && !screen.EditorBuildButton.IsEnabled,
                "Gültige Ergänzung fehlt oder wurde ohne Bestätigung gebunden.");
            screen.EditorProfilesSection.BringIntoView();
            screen.UpdateLayout();
            screen.EditorBaseProfile.SelectedValue = "Kurz";
            Check(project.Profiles.Base == "Kurz" && project.Productive.PiccKeySettings == "0F" &&
                project.Values["place"] == "WEST" && screen.EditorVariantPreview.Text.Contains("4 Ziffern"),
                "Offener Entwurf behält unpassende Vorgaben oder verliert seine Projektdaten.");
            checks.Add("Profilwahl · Abbruch und AID-Konflikt erhalten den Entwurf. Zusatzprofil und Variantenwechsel aktualisieren die Felder.");

            screen.editorProductiveKeys.Single().Value = new string('A', 32);
            screen.EditorBaseProfile.SelectedValue = "Lang";
            Check(screen.EditorProfileConflict.Visibility == Visibility.Visible && project.Profiles.Base == "Kurz" &&
                Equals(screen.EditorBaseProfile.SelectedValue, "Kurz") && screen.HasUnsavedEditorKeys &&
                screen.editorProductiveKeys.Single().Value.Length == 32, "Variantenwechsel verlor ungesicherte Schlüssel.");
            screen.EditorCardMode.SelectedValue = CardOperationMode.ExtendExisting;
            Check(Equals(screen.EditorCardMode.SelectedValue, CardOperationMode.FullCard) &&
                screen.editorProductiveKeys.Single().Value.Length == 32, "Kartenerweiterung verdrängte ungesicherte Schlüssel.");
            screen.ClearEditor();
            screen.Navigate("Profiles");
            screen.LoadProfiles("Kurz");
            TeamUi.Click(screen.ProfileStartButton);
            Check(screen.currentPage == "Editor" && screen.editorProject!.Profiles.Base == "Kurz" &&
                screen.EditorProfileConflict.Visibility == Visibility.Collapsed, "Direkter Projektstart oder Konfliktanzeige falsch.");
            screen.editorValues.Single().Value = "WEST";
            screen.EditorCardMode.SelectedValue = CardOperationMode.ExtendExisting;
            Check(screen.EditorAdditionalLabel.Text.Contains("mindestens") && screen.editorStepTarget == screen.EditorProfilesSection &&
                !screen.EditorBuildButton.IsEnabled && !screen.EditorGenerateKeysButton.IsEnabled &&
                !screen.EditorChooseLibraryButton.IsEnabled, "Erweiterung ohne Zusatzprofil führt zum falschen Schritt.");
            screen.EditorCustomerProfiles.SelectedItems.Add(Extra("Zusatz"));
            Check(!screen.EditorChooseLibraryButton.IsEnabled && screen.editorStepTarget == screen.EditorProfilesSection,
                "Zusatzprofil ohne neue Anwendung reicht nicht für eine Erweiterung.");
            screen.EditorCustomerProfiles.SelectedItems.Remove(Extra("Zusatz"));
            screen.EditorCardMode.SelectedValue = CardOperationMode.FullCard;
            Check(screen.EditorChooseLibraryButton.IsEnabled && screen.EditorVariantPreview.Text.Contains("4 Ziffern") &&
                screen.editorValues.Single().Value == "WEST",
                "Beim Wechsel zur vollständigen Karte fehlt die reguläre Auswahl.");
            var addition = editing.Clone(conflict);
            addition.Profile.Id = "Erweiterung";
            addition.Profile.Name = "Ergänzende Anwendung";
            addition.Variables[1].Id = "newNumber";
            addition.Applications[0].Files[0].Coding!.Recipe[0].Source = "newNumber";
            store.SaveCustomer(addition, FileRevision.Missing);
            screen.RefreshOpenEditorAfterProfileLibraryChange();
            screen.EditorCardMode.SelectedValue = CardOperationMode.ExtendExisting;
            screen.EditorCustomerProfiles.SelectedItems.Add(Extra("Erweiterung"));
            Check(screen.editorProductiveKeys.Count == 1 && screen.editorProductiveKeys.Single().Aid == "F00002" &&
                screen.EditorVariantPreview.Text.Contains("7 Ziffern") && !screen.EditorVariantPreview.Text.Contains("4 Ziffern") &&
                screen.EditorBindProfilesButton.IsEnabled && !screen.EditorBuildButton.IsEnabled,
                "Erweiterung zeigt Grundprofilfelder an oder erlaubt einen ungeprüften Build.");
            checks.Add("Profilwahl · Ungesicherte Schlüssel geschützt, Direktstart und Pflichtauswahl für Erweiterungen geprüft.");

            screen.ClearEditor();
            screen.LoadProfiles("Lang");
            screen.StartProjectWithVariant(selected);
            var active = screen.editorProject!;
            screen.EditorProjectName.Text = "Prüfung der Version";
            second.Profile.Version = "1.1";
            store.SaveBase(second, sourceRevision);
            try { screen.SaveEditorProject(false); throw new Exception("Veraltete Profilversion im Projekt gespeichert."); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("inzwischen geändert")) { }
            Check(screen.EditorReloadProfilesButton.Visibility == Visibility.Visible && !screen.EditorBuildButton.IsEnabled &&
                !screen.EditorSaveButton.IsEnabled && screen.editorSourcePath.Length == 0,
                "Fremder Profilstand blockiert das Projekt nicht.");
            TeamUi.Click(screen.EditorReloadProfilesButton);
            Check(screen.editorProject == active && screen.editorDirty && active.Project.Name == "Prüfung der Version" &&
                screen.EditorBindProfilesButton.IsEnabled && !screen.EditorSaveButton.IsEnabled &&
                ProfileBindingService.Evaluate(active, screen.editorLibrary!).Single().State == ProfileBindingState.VersionMismatch,
                "Neu laden hat einen geänderten Profilstand ungefragt gebunden.");
            screen.ClearEditor();
            try
            {
                screen.StartProjectWithVariant(selected);
                throw new Exception("Veraltete Auswahl wurde als Projekt geöffnet.");
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("inzwischen geändert")) { }
            Check(screen.editorProject is null, "Fremde Version stillschweigend übernommen.");
            screen.ExpertModeToggle.IsChecked = true;
            screen.Navigate("Profiles");
            screen.LoadProfiles("Lang");
            Inspect<ProfileHistoryWindow>(screen.ProfileHistoryButton, history =>
            {
                history.RunSelfTest();
                Check(history.HistoryGrid.Items.Count == 2 && history.HistoryIntro.Text.Contains("Grundprofil") &&
                    history.RestoreButton.IsEnabled, "Historie eines verwalteten Grundprofils fehlt.");
            });
            ProfileEditorWindow.VerifyVariantSave(store, first, firstPath);
            checks.Add("Profilwahl · Zwischenzeitliche Version vor Projektstart erkannt, Grundprofilhistorie geöffnet und Kopie gegen Überschreiben geschützt.");
            checks.Add("Profilwahl · Längenliste und Bereich, Variablenumbenennung, offene Eingaben in vier Bereichen und konkurrierende Bearbeitung.");
        }
        finally
        {
            screen.ClearEditor();
            screen.Close();
        }

        void Inspect<T>(Button button, Action<T> test) where T : Window
        {
            Exception? failure = null;
            var handled = false;
            var operation = screen.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (screen.OwnedWindows.OfType<T>().SingleOrDefault() is not { } dialog) return;
                try
                {
                    dialog.Opacity = 0;
                    dialog.UpdateLayout();
                    VerifyAutomationContract(dialog);
                    test(dialog);
                    handled = true;
                }
                catch (Exception ex) { failure = ex; }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }));
            try { TeamUi.Click(button); }
            finally { operation.Abort(); }
            if (failure is not null) throw failure;
            Check(handled, "Dialog fehlt: " + typeof(T).Name);
        }

        ProfileDefinition Variant(string id, int length, string aid, string settings)
        {
            var profile = editing.CreateBase();
            profile.Profile.Id = id;
            profile.Profile.Code = "TEST-" + length;
            profile.Profile.Name = "Testausweis";
            profile.Picc = new() { ProductiveKeySettings = settings };
            profile.Variables.Add(new() { Id = "serial", Label = "Ausweisnummer", Scope = "card", Type = "digits", Length = length, Required = true });
            profile.Variables.Add(new() { Id = "place", Label = "Standort", Scope = "project", Type = "text", Length = 4, Default = "QVZT" });
            profile.Applications.Add(new()
            {
                Id = aid, Name = "Übung", KeyType = "DF_KEY_AES", KeyCount = 1,
                TransportKeySettings = "0F", ProductiveKeySettings = "0F", ChangeKeyMode = "ChangeKeyUsingMK",
                Files = [new()
                {
                    Name = "Ausweis", Type = "StdDataFile", Size = length, Communication = "CM_ENCRYPT",
                    Coding = new() { Output = "synthetic.hex", Recipe = [new() { Op = "asciiDigits", Source = "serial", Width = length }] }
                }]
            });
            return profile;
        }
    }
}

public partial class ProfileEditorWindow
{
    internal static void VerifyVariantSave(ProfileStore store, ProfileDefinition source, string sourcePath)
    {
        var original = ConcurrentFileWriter.Capture(sourcePath);
        var draft = new ProfileEditingService().CreateBaseVariantDraft(source, [source.Profile.Id]);
        var window = new ProfileEditorWindow(draft, store, isNew: true, copyDraft: true);
        try
        {
            window.VariableLengthRule.SelectedIndex = 1;
            window.VariableAllowed.Text = "3,4";
            window.VariableId.Text = "newSerial";
            if (window.SaveProfileButton.IsEnabled || window.ExactLengthFields.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Offene Längenregel wurde ignoriert.");
            try { window.SaveValidatedProfile(); throw new InvalidOperationException("Unausgeführte Eingabe wurde gespeichert."); }
            catch (InvalidDataException ex) when (ex.Message.Contains("Variable übernehmen")) { }
            window.ApplyVariable_Click(window, new RoutedEventArgs());
            if (!window.SaveProfileButton.IsEnabled || window.selectedVariable?.AllowedLengths?.SequenceEqual([3, 4]) != true ||
                window.selectedVariable.Length is not null || window.selectedFile!.Coding!.Recipe[0].Source != "newSerial")
                throw new InvalidOperationException("Längenliste oder Referenz der umbenannten Variable nicht übernommen.");
            window.VariableLengthRule.SelectedIndex = 2;
            window.VariableMin.Text = "2";
            window.VariableMax.Text = "4";
            window.ApplyVariable_Click(window, new RoutedEventArgs());
            if (window.selectedVariable is not { AllowedLengths: null, MinLength: 2, MaxLength: 4, Length: null })
                throw new InvalidOperationException("Verdeckte Längenregel wurde gespeichert.");
            window.ApplicationTab.IsSelected = true;
            window.ApplicationName.Text = "Entwurf";
            Discard(window.ApplicationInputs);
            window.FileSize.Text = "8";
            Discard(window.FileInputs);
            window.RecipeTab.IsSelected = true;
            window.RecipeGrid.SelectedIndex = 0;
            window.RecipeWidth.Text = "6";
            Discard(window.RecipeInputs);
            if (window.ApplicationName.Text == "Entwurf" || window.FileSize.Text != "4" || window.RecipeWidth.Text != "4")
                throw new InvalidOperationException("Offene Änderungen wurden nicht zurückgesetzt.");
            window.ProfileId.Text = source.Profile.Id;
            try { window.SaveValidatedProfile(); throw new InvalidOperationException("Bestehende ID für eine Variante akzeptiert."); }
            catch (InvalidDataException ex) when (ex.Message.Contains("schon vergeben")) { }
            window.ProfileId.Text = draft.Profile.Id;
            if (window.SaveValidatedProfile() != store.GetBasePath(draft.Profile.Id) ||
                store.Load().Get(draft.Profile.Id).Profile.Kind != "base" || ConcurrentFileWriter.Capture(sourcePath) != original)
                throw new InvalidOperationException("Variante ohne neue ID oder mit veränderter Vorlage gespeichert.");
            var other = new ProfileEditorWindow(source, store, isNew: false);
            try
            {
                other.ProfileVersion.Text = "1.2";
                var changed = new ProfileEditingService().Clone(source);
                changed.Profile.Version = "1.1";
                store.SaveBase(changed, original);
                try { other.SaveValidatedProfile(); throw new InvalidOperationException("Fremde Version im offenen Editor überschrieben."); }
                catch (ConcurrentFileChangeException) { }
                if (store.Load().Get(source.Profile.Id).Profile.Version != "1.1")
                    throw new InvalidOperationException("Falscher Profilstand nach konkurrierender Bearbeitung.");
            }
            finally
            {
                other.dirty = false;
                other.Close();
            }
        }
        finally
        {
            window.pendingInputs = null;
            window.dirty = false;
            window.Close();
        }

        void Discard(GroupBox expected)
        {
            if (window.pendingInputs != expected || window.SaveProfileButton.IsEnabled)
                throw new InvalidOperationException("Ungesicherte Eingabe übersehen: " + expected.Name);
            window.DiscardInput_Click(window, new RoutedEventArgs());
        }
    }
}
