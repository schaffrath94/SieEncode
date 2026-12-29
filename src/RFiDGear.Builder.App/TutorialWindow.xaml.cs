using System.Windows;
using System.Windows.Controls;

namespace RFiDGear.Builder.App;

public partial class TutorialWindow : Window
{
    private readonly TutorialStep[] steps =
    [
        new("1 · Übersicht", "Was möchten Sie tun?",
            "„Projekt auswählen“ öffnet die Bibliothek. Für einen offenen Entwurf wählen Sie „Entwurf fortsetzen“. Ist der Auftrag schon geladen, führt „Kodierstation öffnen“ zu Ihren Eingaben zurück.",
            "Projekt und Kartendaten können Sie ohne Reader prüfen. Das Öffnen einer Station startet keine Kartenaktion.", "Home"),
        new("2 · Arbeitsplatz", "Ordner und Leser einrichten",
            "Wählen Sie unter „Ordner und Leser“ den Projektordner und den übergeordneten Profilordner. Legen Sie den Sicherungsordner außerhalb des Projektordners fest und wählen Sie „Einstellungen speichern“.",
            "Für den ersten Durchlauf reichen Testordner und Testdaten. Die Einrichtung des Readers kommt erst in Schritt 11.", "WorkplaceTab"),
        new("3 · Mein Zugang", "Vorhandenen Zugang prüfen",
            "Wählen Sie „Status neu prüfen“. Fehlt der persönliche Zugang, wählen Sie „Persönlichen Zugang einrichten“. Für einen Teamzugang geben Sie nur die öffentliche Einladung an die Verwaltung weiter.",
            "Fingerabdrücke unabhängig abgleichen. Eine registrierte Gruppe allein liefert noch keine Schlüssel.", "PersonalAccessTab"),
        new("4 · Profile", "Die richtige Variante wählen",
            "Gehen Sie zu „Projekte“ und wählen Sie „Neues Projekt“. Prüfen Sie die Kennung und die Länge der Eingabe. Bei mehreren Varianten wählen Sie „Mit dieser Variante starten“. In der erweiterten Ansicht können Sie die Profile verwalten.",
            "Ein Grundprofil legt die Basis fest. Zusatzprofile erweitern sie. Neue Profilversionen ersetzen bestehende Bindungen nicht automatisch.", "Profiles"),
        new("5 · Projekt", "Projekt anlegen oder öffnen",
            "Wählen Sie ein bestehendes Projekt oder legen Sie ein neues an. Im Entwurf zuerst Name, Profile und Pflichtfelder prüfen. „Zu den Schlüsseln“ führt zur Auswahl der Schlüsselquelle.",
            "Ist nur ein gebautes Projekt vorhanden, prüfen Sie die verfügbaren Aktionen. Fehlende Schlüssel lassen sich durch neu erzeugte Schlüssel nicht wiederherstellen.", "Projects"),
        new("6 · Schlüsselquelle", "Welche Schlüssel gehören zum Projekt?",
            "Für einen Teambestand wählen Sie „Schlüssel aus Bibliothek wählen“. Vergleichen Sie die Versionen vor und nach dem Lauf. Für ein unabhängiges Projekt prüfen Sie im eigenen Vault die Empfänger und sichern den Recovery-Zugang.",
            "Fehlt der Zugriff auf die Bibliothek, klären Sie die Freigabe mit der Verwaltung. Keine Ersatzschlüssel erzeugen.", "Editor"),
        new("7 · Projektprüfung", "Ein Projekt zur Station bringen",
            "Wählen Sie nach dem Speichern die passende Projektzeile und „Zur Kodierstation“. Bei geschützten Projekten den Zugang prüfen. „Projekt prüfen“ zeigt die Projektbefunde auch ohne Kartendaten.",
            "Beheben Sie Fehler am Projekt zuerst. Die Projektprüfung erteilt keine Schreibfreigabe.", "Projects"),
        new("8 · Einzelkarte", "Eingaben lokal prüfen",
            "Kontrollieren Sie den Projektnamen. Füllen Sie die Felder aus und wählen Sie „Daten lokal prüfen (Enter)“. Die Projektprüfung ist enthalten. Bei einem Fehler korrigieren Sie das genannte Feld und prüfen erneut.",
            "„DATEN LOKAL GEPRÜFT“ bestätigt die Aufbereitung im Speicher. Keine Karte wurde beschrieben und keine Nummer vergeben.", "Station"),
        new("9 · Serie und Liste", "Woher kommt die Nummer?",
            "Öffnen Sie „Einzelkarte · Serienmodus ändern“. Wählen Sie „Fortlaufend“ und geben Sie Nummer und Schrittweite ein. Für „Liste“ wählen Sie das Nummernfeld und „TXT / CSV laden“. Korrigieren Sie übernommene Werte an der Quelle.",
            "Nur der angezeigte Datensatz wird geprüft. Zurück bei „Einzel“ sehen Sie wieder Ihre manuelle Eingabe.", "Station"),
        new("10 · Prüfumfang", "Was sieht das Projekt vor?",
            "Wählen Sie unter „Projektvorgaben“ ein gespeichertes Projekt und „Prüfumfang anzeigen“. Klappen Sie eine AID auf und wählen Sie eine Datei. Rechts sehen Sie die geplante Größe und die Zugriffsrechte.",
            "Die Vorschau kennt den Karteninhalt nicht. Eine fehlende oder unvollständige Inventur belegt keine leere Karte.", "TestStation"),
        new("11 · Reader", "Den Reader vorbereiten",
            "Unter „Ordner und Leser“ zuerst „Installation prüfen“ wählen. Für die Einrichtung ohne Karte „Reader-Einstellungen in RFiDGear öffnen“ wählen. Einen Reader auswählen, speichern und RFiDGear schließen.",
            "Automatisches Laden von Projekten ausschließen. Die Installationsprüfung allein bestätigt keine Readerverbindung.", "WorkplaceTab"),
        new("12 · Testkarte", "Eine Karte erkennen",
            "Nur am freigegebenen Testplatz eine Testkarte auflegen. „Transponder erkennen“ bestätigen und RFiDGear danach schließen. „Karteninfo“ zeigt den Typ. Zum Vergleich „Als Referenz übernehmen“ wählen und eine zweite Abfrage bestätigen.",
            "Die UID nur geschützt einblenden. Eine gleiche Kennung belegt keinen gleichen Karteninhalt. Inventur, Kodierung und Rücklesen bleiben gesperrt.", "TestStation")
    ];

    private readonly Action<string> navigate;
    public TutorialWindow(Action<string> navigate, string currentPage = "Home")
    {
        InitializeComponent(); Title = $"SieEncode {AppIdentity.DisplayVersion} – Hilfe & Tour"; this.navigate = navigate; StepsList.ItemsSource = steps;
        StepsList.SelectedItem = steps.FirstOrDefault(step => step.Page == currentPage) ?? steps[0];
        MainWindow.InitializeAutomationContract(this, "Window.Tutorial");
    }

    public void RunSelfTest() { if (steps.Length != 12 || StepsList.SelectedItem is null) throw new InvalidOperationException("Tutorialschritte sind unvollständig."); MainWindow.VerifyAutomationContract(this); }
    private TutorialStep Current => (TutorialStep)StepsList.SelectedItem;
    private void StepsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StepsList.SelectedItem is not TutorialStep step) return;
        var index = StepsList.SelectedIndex;
        StepNumber.Text = $"Schritt {index + 1} von {steps.Length}";
        StepTitle.Text = step.Heading;
        StepBody.Text = step.Body;
        StepSafety.Text = step.Safety;
        PreviousButton.IsEnabled = index > 0;
        NextButton.IsEnabled = index < steps.Length - 1;
        StepsList.ScrollIntoView(step);
        StepScroll.ScrollToTop();
    }
    private void Previous_Click(object sender, RoutedEventArgs e) => StepsList.SelectedIndex = Math.Max(0, StepsList.SelectedIndex - 1);
    private void Next_Click(object sender, RoutedEventArgs e) => StepsList.SelectedIndex = Math.Min(steps.Length - 1, StepsList.SelectedIndex + 1);
    private void OpenArea_Click(object sender, RoutedEventArgs e) { navigate(Current.Page); Close(); }
    private sealed record TutorialStep(string Title, string Heading, string Body, string Safety, string Page);
}
