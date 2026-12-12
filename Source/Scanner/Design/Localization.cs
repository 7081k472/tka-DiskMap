using System.Windows;
using Scanner.Core;
namespace Scanner.Design;
internal static class UiLocalization
{
 internal static void Apply(string language)
 {
  Texts.Use(language);
  Application.Current.Resources["FurtherInfoLabel"] = Texts.T("Mehr Informationen");
  Application.Current.Resources["ResizeColumnsLabel"] = Texts.T("Spaltenbreite anpassen");
  Application.Current.Resources["BuildChangelogLabel"] = Texts.T("Version und Builddatum – Changelog anzeigen");
  Application.Current.Resources["CheckUpdatesLabel"] = Texts.T("Auf Updates checken");
  Application.Current.Resources["UpdateAvailableLabel"] = Texts.T("Update verfügbar");
  Application.Current.Resources["ChangelogLabel"] = Texts.T("Changelog anzeigen");
  Application.Current.Resources["HelpLabel"] = Texts.T("Anleitung öffnen");
  Application.Current.Resources["SubfoldersLabel"] = Texts.T("Unterordner");
  Application.Current.Resources["LargestFirstLabel"] = Texts.T("Größte zuerst");
  Application.Current.Resources["HoverFolderLabel"] = Texts.T("Ordner im Diagramm auswählen");
  Application.Current.Resources["HistoryLabel"] = Texts.T("Navigationsverlauf");
  Application.Current.Resources["ExitLabel"] = Texts.T("Anwendung beenden");
  Application.Current.Resources["Ui1"] = Texts.T("Installierte Apps");
  Application.Current.Resources["Ui2"] = Texts.T("Papierkorb leeren");
  Application.Current.Resources["Ui3"] = Texts.T("Alle verfügbaren Laufwerke untersuchen");
  Application.Current.Resources["Ui4"] = Texts.T("Dieser PC");
  Application.Current.Resources["Ui5"] = Texts.T("Ordner auswählen");
  Application.Current.Resources["Ui6"] = Texts.T("Favoriten");
  Application.Current.Resources["Ui7"] = Texts.T("Favoritenordner hinzufügen");
  Application.Current.Resources["Ui8"] = Texts.T("Favoritenordner hinzufügen");
  Application.Current.Resources["Ui9"] = Texts.T("Häufig verwendete Ordner hier speichern.");
  Application.Current.Resources["Ui10"] = Texts.T("Laufwerke");
  Application.Current.Resources["Ui11"] = Texts.T("Zurück (Alt+Links)");
  Application.Current.Resources["Ui12"] = Texts.T("Zurück");
  Application.Current.Resources["Ui13"] = Texts.T("Übergeordneter Ordner (Alt+Oben)");
  Application.Current.Resources["Ui14"] = Texts.T("Übergeordneter Ordner");
  Application.Current.Resources["Ui15"] = Texts.T("Aktuellen Ordner neu scannen (F5)");
  Application.Current.Resources["Ui16"] = Texts.T("Aktuellen Ordner neu scannen");
  Application.Current.Resources["Ui17"] = Texts.T("Aktuellen Ordner als Favorit speichern");
  Application.Current.Resources["Ui18"] = Texts.T("Aktuellen Ordner als Favorit speichern");
  Application.Current.Resources["Ui19"] = Texts.T("Scan abbrechen");
  Application.Current.Resources["Ui20"] = Texts.T("Scan abbrechen");
  Application.Current.Resources["Ui21"] = Texts.T("Einstellungen");
  Application.Current.Resources["Ui22"] = Texts.T("Einstellungen");
  Application.Current.Resources["Ui23"] = Texts.T("Ringdiagramm der Speicherbelegung");
  Application.Current.Resources["Ui24"] = Texts.T("Bereit");
  Application.Current.Resources["Ui25"] = Texts.T("Hinweise");
 }
}
