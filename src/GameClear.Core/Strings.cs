namespace GameClear.Core;

public static class Strings
{
    // key | English | French
    const string Table = """
Dashboard|Dashboard|Tableau de bord
Applications|Applications|Applications
Profiles|Profiles|Profils
History|History|Historique
Settings|Settings|Paramètres
Profile|Profile|Profil
Ram|Memory in use|Mémoire utilisée
Cpu|CPU usage|Utilisation CPU
ToClose|Applications to close|Applications à fermer
Footprint|Estimated footprint of targets|Empreinte estimée des cibles
Clean|Clean|Nettoyer
Restore|Restore session|Restaurer la session
Search|Search|Rechercher
SelectAll|Select all|Tout sélectionner
DeselectAll|Deselect all eligible|Tout désélectionner
Sort|Sort by|Trier par
SortRam|RAM|RAM
SortCpu|CPU|CPU
SortName|Name|Nom
ShowProtected|Show protected|Afficher les protégées
OnlyCleanup|Marked for cleanup only|À fermer uniquement
Details|Details|Détails
KeepHint|Checked applications keep running. Unchecked applications are closed by Clean.|Les applications cochées restent ouvertes. Les autres sont fermées par Nettoyer.
Name|Name|Nom
Publisher|Publisher|Éditeur
Processes|Processes|Processus
Status|Status|État
Running|Running|En cours
Path|Executable path|Chemin de l’exécutable
Unknown|Unknown|Inconnu
ForceClose|Force close|Forcer la fermeture
ForceWarning|Force close {0}? Unsaved work will be lost.|Forcer la fermeture de {0} ? Le travail non enregistré sera perdu.
ForceFailed|The application could not be closed.|Impossible de fermer l’application.
ConfirmTitle|Confirm cleanup|Confirmer le nettoyage
ConfirmText|GameClear will ask these applications to close:|GameClear va demander à ces applications de se fermer :
NothingToClose|Nothing to close. Uncheck the applications you want closed first.|Rien à fermer. Décochez d’abord les applications à fermer.
Cancel|Cancel|Annuler
Cleaning|Cleaning...|Nettoyage...
Report|Cleanup report|Rapport de nettoyage
Closed|Closed|Fermées
Skipped|Skipped|Ignorées
Failed|Failed|Échecs
NeedsAttention|Needs your attention|Demandent votre attention
Before|Available RAM before|RAM disponible avant
After|Available RAM after|RAM disponible après
Change|Measured change|Variation mesurée
Duration|Duration|Durée
Exited|Closed|Fermée
AlreadyExited|Had already exited|Déjà fermée
NowProtected|Now protected|Désormais protégée
AccessDenied|Access denied|Accès refusé
StillRunning|Still running|Toujours en cours
WindowOpen|A window is still open, possibly waiting for you|Une fenêtre reste ouverte et attend peut-être votre réponse
Refused|Declined to close|A refusé de se fermer
Restarted|Restarted by itself|S’est relancée
Cancelled|Cancelled|Annulé
Error|Unexpected error|Erreur inattendue
Restored|Applications relaunched: {0}|Applications relancées : {0}
NotRestored|Could not be verified or launched: {0}|Non vérifiées ou non lancées : {0}
RestoreNote|Restore relaunches the programs only. Unsaved work, open documents and exact state may not come back.|La restauration relance uniquement les programmes. Le travail non enregistré, les documents et l’état exact peuvent être perdus.
NothingToRestore|There is no session to restore.|Aucune session à restaurer.
New|New|Nouveau
Duplicate|Duplicate|Dupliquer
Rename|Rename|Renommer
Delete|Delete|Supprimer
Import|Import|Importer
Export|Export|Exporter
ProfileName|Profile name|Nom du profil
DeleteProfile|Delete profile {0}?|Supprimer le profil {0} ?
ImportFailed|This file is not a valid GameClear profile.|Ce fichier n’est pas un profil GameClear valide.
NoHistory|No cleanup recorded yet.|Aucun nettoyage enregistré.
ClearHistory|Clear history|Effacer l’historique
LaunchAtStartup|Launch at Windows startup|Lancer au démarrage de Windows
StartMinimized|Start minimized|Démarrer réduit
MinimizeToTray|Closing the window keeps GameClear in the tray|Fermer la fenêtre garde GameClear dans la zone de notification
ConfirmCleanup|Confirm before cleanup|Confirmer avant le nettoyage
RememberLastProfile|Remember last profile|Mémoriser le dernier profil
RefreshSeconds|Refresh interval while open (seconds)|Intervalle d’actualisation, fenêtre ouverte (secondes)
SessionRestore|Enable session restoration|Activer la restauration de session
HistoryEnabled|Keep local cleanup history|Conserver l’historique local
HistoryDays|History retention (days)|Durée de conservation (jours)
Language|Language|Langue
Theme|Theme|Thème
dark|Dark|Sombre
light|Light|Clair
Shortcuts|Keyboard shortcuts|Raccourcis clavier
OpenKey|Open GameClear|Ouvrir GameClear
CleanKey|Clean|Nettoyer
RestoreKey|Restore session|Restaurer la session
HotkeyFailed|A shortcut is invalid or already used by another application: {0}|Raccourci invalide ou déjà utilisé par une autre application : {0}
Reset|Reset settings|Réinitialiser les paramètres
Open|Open GameClear|Ouvrir GameClear
CleanNow|Clean now|Nettoyer maintenant
SwitchProfile|Switch profile|Changer de profil
Pause|Pause monitoring|Suspendre la surveillance
Exit|Exit|Quitter
Paused|Monitoring paused|Surveillance suspendue
None|Can be closed|Peut être fermée
Self|GameClear itself|GameClear lui-même
SystemProcess|Core Windows process|Processus central de Windows
Unverified|Identity could not be verified|Identité non vérifiable
OtherUser|Belongs to another user|Appartient à un autre utilisateur
OtherSession|Runs in another session|S’exécute dans une autre session
Critical|Critical process|Processus critique
ProtectedProcess|Protected by Windows|Protégé par Windows
Service|Windows service|Service Windows
WindowsComponent|Windows component|Composant Windows
Security|Security software|Logiciel de sécurité
AntiCheat|Anti-cheat software|Logiciel anti-triche
Hardware|Driver or hardware component|Pilote ou composant matériel
AudioNetwork|Audio or network component|Composant audio ou réseau
BadSignature|Invalid digital signature|Signature numérique invalide
""";

    public static IReadOnlyDictionary<string, string> English { get; } = Load(1);
    public static IReadOnlyDictionary<string, string> French { get; } = Load(2);

    static Dictionary<string, string> Load(int column) =>
        Table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('|'))
            .ToDictionary(parts => parts[0], parts => parts[column]);

    public static string Get(string language, string key) =>
        (language == "fr" ? French : English).GetValueOrDefault(key, key);
}
