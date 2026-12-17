namespace GameClear.Core;

public static class Strings
{
    // key | English | French | Spanish
    const string Table = """
Dashboard|Dashboard|Tableau de bord|Panel
Applications|Applications|Applications|Aplicaciones
Profiles|Profiles|Profils|Perfiles
History|History|Historique|Historial
Settings|Settings|Paramètres|Configuración
Profile|Profile|Profil|Perfil
Ram|Memory in use|Mémoire utilisée|Memoria en uso
Cpu|CPU usage|Utilisation CPU|Uso de CPU
ToClose|Applications to close|Applications à fermer|Aplicaciones por cerrar
Footprint|Estimated footprint of targets|Empreinte estimée des cibles|Memoria estimada de los objetivos
Clean|Clean|Nettoyer|Limpiar
Restore|Restore session|Restaurer la session|Restaurar sesión
Search|Search|Rechercher|Buscar
SelectAll|Select all|Tout sélectionner|Seleccionar todo
DeselectAll|Deselect all eligible|Tout désélectionner|Desmarcar todas las permitidas
Sort|Sort by|Trier par|Ordenar por
SortRam|RAM|RAM|RAM
SortCpu|CPU|CPU|CPU
SortName|Name|Nom|Nombre
ShowProtected|Show protected|Afficher les protégées|Mostrar protegidas
OnlyCleanup|Marked for cleanup only|À fermer uniquement|Solo las que se cerrarán
Details|Details|Détails|Detalles
KeepHint|Checked applications keep running. Unchecked applications are closed by Clean.|Les applications cochées restent ouvertes. Les autres sont fermées par Nettoyer.|Las aplicaciones marcadas siguen abiertas. Limpiar cierra las desmarcadas.
Name|Name|Nom|Nombre
Publisher|Publisher|Éditeur|Editor
Processes|Processes|Processus|Procesos
Status|Status|État|Estado
Running|Running|En cours|En ejecución
Path|Executable path|Chemin de l’exécutable|Ruta del ejecutable
Unknown|Unknown|Inconnu|Desconocido
ForceClose|Force close|Forcer la fermeture|Forzar cierre
ForceWarning|Force close {0}? Unsaved work will be lost.|Forcer la fermeture de {0} ? Le travail non enregistré sera perdu.|¿Forzar el cierre de {0}? Se perderá el trabajo sin guardar.
ForceFailed|The application could not be closed.|Impossible de fermer l’application.|No se pudo cerrar la aplicación.
ConfirmTitle|Confirm cleanup|Confirmer le nettoyage|Confirmar limpieza
ConfirmText|GameClear will ask these applications to close:|GameClear va demander à ces applications de se fermer :|GameClear pedirá a estas aplicaciones que se cierren:
NothingToClose|Nothing to close. Uncheck the applications you want closed first.|Rien à fermer. Décochez d’abord les applications à fermer.|No hay nada que cerrar. Primero desmarca las aplicaciones que quieras cerrar.
Cancel|Cancel|Annuler|Cancelar
Cleaning|Cleaning...|Nettoyage...|Limpiando...
Report|Cleanup report|Rapport de nettoyage|Informe de limpieza
Closed|Closed|Fermées|Cerradas
Skipped|Skipped|Ignorées|Omitidas
Failed|Failed|Échecs|Fallidas
NeedsAttention|Needs your attention|Demandent votre attention|Requieren tu atención
Before|Available RAM before|RAM disponible avant|RAM disponible antes
After|Available RAM after|RAM disponible après|RAM disponible después
Change|Measured change|Variation mesurée|Cambio medido
Duration|Duration|Durée|Duración
Exited|Closed|Fermée|Cerrada
AlreadyExited|Had already exited|Déjà fermée|Ya estaba cerrada
NowProtected|Now protected|Désormais protégée|Ahora protegida
AccessDenied|Access denied|Accès refusé|Acceso denegado
StillRunning|Still running|Toujours en cours|Sigue en ejecución
WindowOpen|A window is still open, possibly waiting for you|Une fenêtre reste ouverte et attend peut-être votre réponse|Sigue una ventana abierta, quizá esperando tu respuesta
Refused|Declined to close|A refusé de se fermer|Se negó a cerrarse
Restarted|Restarted by itself|S’est relancée|Se reinició sola
Cancelled|Cancelled|Annulé|Cancelada
Error|Unexpected error|Erreur inattendue|Error inesperado
Restored|Applications relaunched: {0}|Applications relancées : {0}|Aplicaciones reabiertas: {0}
NotRestored|Could not be verified or launched: {0}|Non vérifiées ou non lancées : {0}|No se pudieron verificar o abrir: {0}
RestoreNote|Restore relaunches the programs only. Unsaved work, open documents and exact state may not come back.|La restauration relance uniquement les programmes. Le travail non enregistré, les documents et l’état exact peuvent être perdus.|Restaurar solo vuelve a abrir los programas. El trabajo sin guardar, los documentos abiertos y el estado exacto pueden perderse.
NothingToRestore|There is no session to restore.|Aucune session à restaurer.|No hay ninguna sesión que restaurar.
New|New|Nouveau|Nuevo
Duplicate|Duplicate|Dupliquer|Duplicar
Rename|Rename|Renommer|Renombrar
Delete|Delete|Supprimer|Eliminar
Import|Import|Importer|Importar
Export|Export|Exporter|Exportar
ProfileName|Profile name|Nom du profil|Nombre del perfil
DeleteProfile|Delete profile {0}?|Supprimer le profil {0} ?|¿Eliminar el perfil {0}?
ImportFailed|This file is not a valid GameClear profile.|Ce fichier n’est pas un profil GameClear valide.|Este archivo no es un perfil válido de GameClear.
NoHistory|No cleanup recorded yet.|Aucun nettoyage enregistré.|Todavía no hay limpiezas registradas.
ClearHistory|Clear history|Effacer l’historique|Borrar historial
LaunchAtStartup|Launch at Windows startup|Lancer au démarrage de Windows|Iniciar con Windows
StartMinimized|Start minimized|Démarrer réduit|Iniciar minimizado
MinimizeToTray|Closing the window keeps GameClear in the tray|Fermer la fenêtre garde GameClear dans la zone de notification|Al cerrar la ventana, GameClear sigue en la bandeja del sistema
ConfirmCleanup|Confirm before cleanup|Confirmer avant le nettoyage|Confirmar antes de limpiar
RememberLastProfile|Remember last profile|Mémoriser le dernier profil|Recordar el último perfil
RefreshSeconds|Refresh interval while open (seconds)|Intervalle d’actualisation, fenêtre ouverte (secondes)|Intervalo de actualización con la ventana abierta (segundos)
SessionRestore|Enable session restoration|Activer la restauration de session|Activar la restauración de sesión
HistoryEnabled|Keep local cleanup history|Conserver l’historique local|Guardar historial local de limpiezas
HistoryDays|History retention (days)|Durée de conservation (jours)|Conservación del historial (días)
Language|Language|Langue|Idioma
Theme|Theme|Thème|Tema
dark|Dark|Sombre|Oscuro
light|Light|Clair|Claro
Shortcuts|Keyboard shortcuts|Raccourcis clavier|Atajos de teclado
OpenKey|Open GameClear|Ouvrir GameClear|Abrir GameClear
CleanKey|Clean|Nettoyer|Limpiar
RestoreKey|Restore session|Restaurer la session|Restaurar sesión
HotkeyFailed|A shortcut is invalid or already used by another application: {0}|Raccourci invalide ou déjà utilisé par une autre application : {0}|Un atajo no es válido o ya lo usa otra aplicación: {0}
Reset|Reset settings|Réinitialiser les paramètres|Restablecer configuración
Open|Open GameClear|Ouvrir GameClear|Abrir GameClear
CleanNow|Clean now|Nettoyer maintenant|Limpiar ahora
SwitchProfile|Switch profile|Changer de profil|Cambiar de perfil
Pause|Pause monitoring|Suspendre la surveillance|Pausar la supervisión
Exit|Exit|Quitter|Salir
Paused|Monitoring paused|Surveillance suspendue|Supervisión en pausa
None|Can be closed|Peut être fermée|Se puede cerrar
Self|GameClear itself|GameClear lui-même|El propio GameClear
SystemProcess|Core Windows process|Processus central de Windows|Proceso central de Windows
Unverified|Identity could not be verified|Identité non vérifiable|No se pudo verificar la identidad
OtherUser|Belongs to another user|Appartient à un autre utilisateur|Pertenece a otro usuario
OtherSession|Runs in another session|S’exécute dans une autre session|Se ejecuta en otra sesión
Critical|Critical process|Processus critique|Proceso crítico
ProtectedProcess|Protected by Windows|Protégé par Windows|Protegido por Windows
Service|Windows service|Service Windows|Servicio de Windows
WindowsComponent|Windows component|Composant Windows|Componente de Windows
Security|Security software|Logiciel de sécurité|Software de seguridad
AntiCheat|Anti-cheat software|Logiciel anti-triche|Software antitrampas
Hardware|Driver or hardware component|Pilote ou composant matériel|Controlador o componente de hardware
AudioNetwork|Audio or network component|Composant audio ou réseau|Componente de audio o red
BadSignature|Invalid digital signature|Signature numérique invalide|Firma digital no válida
""";

    public static IReadOnlyDictionary<string, string> English { get; } = Load(1);
    public static IReadOnlyDictionary<string, string> French { get; } = Load(2);
    public static IReadOnlyDictionary<string, string> Spanish { get; } = Load(3);

    static Dictionary<string, string> Load(int column) =>
        Table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('|'))
            .ToDictionary(parts => parts[0], parts => parts[column]);

    public static string Get(string language, string key) =>
        (language switch { "fr" => French, "es" => Spanish, _ => English }).GetValueOrDefault(key, key);
}
