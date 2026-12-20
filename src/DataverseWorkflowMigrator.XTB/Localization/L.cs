using System;
using System.Collections.Generic;

namespace DataverseWorkflowMigrator.XTB.Localization
{
    /// <summary>Texts of the screens: English by default, French when chosen in the toolbar.</summary>
    internal static class L
    {
        private static readonly Dictionary<string, (string En, string Fr)> Table = new Dictionary<string, (string, string)>(StringComparer.Ordinal);

        static L()
        {
            foreach (var (key, en, fr) in Texts) Table[key] = (en, fr);
        }

        /// <summary>"fr" for French; anything else is English.</summary>
        public static string Language { get; set; } = "en";

        public static bool IsFrench => string.Equals(Language, "fr", StringComparison.OrdinalIgnoreCase);

        public static string T(string key) => Table.TryGetValue(key, out var text) ? (IsFrench ? text.Fr : text.En) : key;

        public static string F(string key, params object?[] args) => string.Format(T(key), args);

        /// <summary>The French text of a key when the screens are in French; otherwise <paramref name="english"/> (labels kept in the code).</summary>
        public static string FrenchOr(string key, string english) => IsFrench && Table.TryGetValue(key, out var text) ? text.Fr : english;

        private static readonly (string Key, string En, string Fr)[] Texts =
        {
            ("Toolbar.Load", "Load workflows", "Charger les workflows"),
            ("Toolbar.Solution", "Solution:", "Solution :"),
            ("Toolbar.AllSolutions", "All solutions", "Toutes les solutions"),
            ("Toolbar.Drafts", "Include drafts", "Inclure les brouillons"),
            ("Toolbar.History", "Run history (30/90 days)", "Historique (30/90 jours)"),
            ("Toolbar.Export", "Export to Excel", "Exporter vers Excel"),
            ("Toolbar.Convert", "Convert to cloud flow", "Convertir en cloud flow"),
            ("Toolbar.Language", "Language", "Langue"),
            ("Toolbar.Score", "Score settings…", "Réglages du score…"),

            ("Score.Title", "Score settings", "Réglages du score"),
            ("Score.Help", "Points per element, level thresholds and indicative effort. A loaded audit is scored again when you click OK.",
                "Points par élément, seuils des niveaux et charge indicative. Un audit chargé est recalculé dès que vous cliquez sur OK."),
            ("Score.Reset", "Default values", "Valeurs par défaut"),
            ("Score.Cat.1. Points per element", "", "1. Points par élément"),
            ("Score.Cat.2. Level thresholds (score)", "", "2. Seuils des niveaux (score)"),
            ("Score.Cat.3. Indicative effort (days per workflow)", "", "3. Charge indicative (jours par workflow)"),
            ("Score.AutomaticStep", "", "Étape automatique|Créer, mettre à jour, affecter, modifier le statut, arrêter, envoyer un e-mail."),
            ("Score.ConditionBranch", "", "Branche de condition|Chaque branche d'une condition (Si, Sinon si, Sinon)."),
            ("Score.NestingLevel", "", "Niveau d'imbrication|Chaque niveau d'imbrication au-delà du premier."),
            ("Score.RelatedRecord", "", "Enregistrement lié|Chaque enregistrement lié lu (une action Obtenir une ligne)."),
            ("Score.EmailTemplate", "", "Modèle d'e-mail|Chaque e-mail envoyé à partir d'un modèle."),
            ("Score.WaitTimeout", "", "Attente (délai)|Chaque attente d'une durée ou jusqu'à une date."),
            ("Score.WaitCondition", "", "Condition d'attente|Chaque attente qu'une colonne change (boucle de relecture dans le flow)."),
            ("Score.ChildWorkflow", "", "Workflow enfant|Chaque workflow enfant démarré."),
            ("Score.CustomActivity", "", "Activité personnalisée|Chaque activité de workflow personnalisée (à porter dans une Custom API)."),
            ("Score.ActionCall", "", "Action appelée|Chaque étape Exécuter une action (action ou Custom API)."),
            ("Score.RealTime", "", "Workflow temps réel|Ajouté une fois pour un workflow temps réel (synchrone)."),
            ("Score.UnknownStep", "", "Activité inconnue|Chaque activité que le parseur ne reconnaît pas."),
            ("Score.SimpleMax", "", "Simple jusqu'à|Score le plus haut du niveau Simple."),
            ("Score.MediumMax", "", "Moyen jusqu'à|Score le plus haut du niveau Moyen."),
            ("Score.ComplexMax", "", "Complexe jusqu'à|Score le plus haut du niveau Complexe ; au-delà, À repenser."),
            ("Score.SimpleDays", "", "Simple|Jours par workflow Simple (tests uniquement)."),
            ("Score.MediumDays", "", "Moyen|Jours par workflow Moyen."),
            ("Score.ComplexDays", "", "Complexe|Jours par workflow Complexe."),
            ("Score.RedesignDays", "", "À repenser|Jours par workflow à repenser (atelier de conception compris)."),
            ("Dialog.Ok", "OK", "OK"),
            ("Dialog.Cancel", "Cancel", "Annuler"),

            ("Tab.Audit", "Audit", "Audit"),
            ("Tab.Conversion", "Conversion", "Conversion"),

            ("Audit.Empty", "Load the workflows to start the audit. Nothing is written in the environment.", "Chargez les workflows pour lancer l'audit. Rien n'est écrit dans l'environnement."),
            ("Audit.Summary", "{0} workflows · Simple {1} · Medium {2} · Complex {3} · Redesign {4} · Convertible {5} · Estimated effort {6:0.##} days",
                "{0} workflows · Simples {1} · Moyens {2} · Complexes {3} · À repenser {4} · Convertibles {5} · Charge estimée {6:0.##} jours"),
            ("Audit.Filter", "Filter:", "Filtrer :"),
            ("Audit.Steps", "Steps", "Étapes"),
            ("Audit.Details", "Details", "Détails"),
            ("Audit.OpenInDataverse", "Open in Dataverse", "Ouvrir dans Dataverse"),
            ("Audit.CopyName", "Copy name", "Copier le nom"),

            ("Col.Name", "Name", "Nom"),
            ("Col.Table", "Table", "Table"),
            ("Col.Triggers", "Triggers", "Déclencheurs"),
            ("Col.Mode", "Mode", "Mode"),
            ("Col.Status", "Status", "Statut"),
            ("Col.Level", "Level", "Niveau"),
            ("Col.Score", "Score", "Score"),
            ("Col.Runs30", "Runs 30 d", "Exéc. 30 j"),
            ("Col.FailureRate", "Failures", "Échecs"),
            ("Col.LastRun", "Last run", "Dernière exéc."),
            ("Col.Target", "Recommended target", "Cible recommandée"),
            ("Col.Convertible", "Convertible", "Convertible"),
            ("Col.ConvertedFlow", "Converted flow", "Flow converti"),
            ("Flow.On", "On", "Activé"),
            ("Flow.Off", "Off", "Désactivé"),
            ("Details.ConvertedFlow", "Already converted: the flow \"{0}\" exists in this environment ({1}).", "Déjà converti : le flow « {0} » existe dans cet environnement ({1})."),
            ("Conv.AlreadyConverted", "This workflow has already been converted: the flow \"{0}\" ({1}) exists in this environment.\n\nThe new zip has the same flow id: importing it replaces that flow. Convert again?",
                "Ce workflow a déjà été converti : le flow « {0} » ({1}) existe dans cet environnement.\n\nLe nouveau zip a le même identifiant de flow : l'importer remplace ce flow. Convertir à nouveau ?"),

            ("Mode.Background", "Background", "Arrière-plan"),
            ("Mode.RealTime", "Real-time", "Temps réel"),
            ("Status.Activated", "Activated", "Activé"),
            ("Status.Draft", "Draft", "Brouillon"),
            ("Level.Simple", "Simple", "Simple"),
            ("Level.Medium", "Medium", "Moyen"),
            ("Level.Complex", "Complex", "Complexe"),
            ("Level.Redesign", "Redesign", "À repenser"),
            ("Target.CloudFlow", "Cloud flow", "Cloud flow"),
            ("Target.ChildFlow", "Child flow", "Child flow"),
            ("Target.InstantFlow", "Instant flow", "Flow instantané"),
            ("Target.Plugin", "C# plug-in", "Plugin C#"),
            ("Target.Redesign", "Redesign", "À repenser"),
            ("Target.Deactivate", "Deactivate (unused)", "Désactiver (inutilisé)"),
            ("Yes", "Yes", "Oui"),
            ("No", "No", "Non"),

            ("Details.Score", "Score {0} ({1})", "Score {0} ({1})"),
            ("Details.Effort", "Indicative effort: {0:0.##} day(s)", "Charge indicative : {0:0.##} jour(s)"),
            ("Details.Convertible", "Can be converted to a cloud flow (gaps listed in the gap report).", "Convertible en cloud flow (écarts listés dans le rapport d'écarts)."),
            ("Details.NotConvertible", "Not converted: {0}", "Non converti : {0}"),
            ("Details.History", "History (30 days): {0} runs, {1} failed, {2} waiting. 90 days: {3} runs. Last run: {4}.",
                "Historique (30 jours) : {0} exécutions, {1} en échec, {2} en attente. 90 jours : {3} exécutions. Dernière : {4}."),
            ("Details.HistoryIncomplete", "Completed system jobs are deleted for this workflow: the history is incomplete.",
                "Les system jobs terminés de ce workflow sont supprimés : l'historique est incomplet."),
            ("Details.HistoryNotLoaded", "Run history not loaded.", "Historique non chargé."),
            ("Details.RealTimeHistory", "Real-time workflow: no system job, no run history.", "Workflow temps réel : aucun system job, pas d'historique."),
            ("Details.ParseError", "XAML error: {0}", "Erreur XAML : {0}"),
            ("Details.Never", "never", "jamais"),
            ("Support.Automatic", "converted", "converti"),
            ("Support.Partial", "partial", "partiel"),
            ("Support.NotConverted", "not converted", "non converti"),
            ("Branch.If", "If {0}", "Si {0}"),
            ("Branch.Otherwise", "Otherwise", "Sinon"),

            ("Conv.Empty", "Select a workflow in the Audit tab, then click \"Convert to cloud flow\". Steps without equivalent become \"Manual step\" actions listed in the gap report.",
                "Sélectionnez un workflow dans l'onglet Audit, puis cliquez sur « Convertir en cloud flow ». Les étapes sans équivalent deviennent des actions « Manual step » listées dans le rapport d'écarts."),
            ("Conv.Settings", "Settings", "Paramètres"),
            ("Conv.Prefix", "Flow name prefix", "Préfixe du nom du flow"),
            ("Conv.ConnectionReference", "Connection reference (logical name)", "Référence de connexion (nom logique)"),
            ("Conv.RunAs", "Run as", "Exécuter en tant que"),
            ("Conv.RunAs.Same", "Closest to the workflow", "Au plus proche du workflow"),
            ("Conv.RunAs.TriggeringUser", "User who made the change", "Utilisateur à l'origine du changement"),
            ("Conv.RunAs.RecordOwner", "Owner of the row", "Propriétaire de la ligne"),
            ("Conv.RunAs.FlowOwner", "Owner of the flow", "Propriétaire du flow"),
            ("Conv.Solution", "Solution unique name", "Nom unique de la solution"),
            ("Conv.SolutionDisplay", "Solution display name", "Nom affiché de la solution"),
            ("Conv.Publisher", "Publisher prefix", "Préfixe de l'éditeur"),
            ("Conv.Preview", "Refresh preview", "Actualiser l'aperçu"),
            ("Conv.Generate", "Save solution zip…", "Enregistrer la solution zip…"),
            ("Conv.Original", "Original steps", "Étapes d'origine"),
            ("Conv.Json", "Flow JSON", "JSON du flow"),
            ("Conv.Gaps", "Gap report", "Rapport d'écarts"),
            ("Conv.Children", "+ {0} child flow(s) in the same solution.", "+ {0} flow(s) enfant(s) dans la même solution."),
            ("Conv.Rate", "{0}: steps converted {1}/{2}, partial {3}, not converted {4}.", "{0} : étapes converties {1}/{2}, partielles {3}, non converties {4}."),
            ("Conv.Saved", "Solution saved:\n{0}\n\nGap report:\n{1}\n\nImport the solution yourself (unmanaged), bind the connection reference, review the flow, then turn it on. Open the folder?",
                "Solution enregistrée :\n{0}\n\nRapport d'écarts :\n{1}\n\nImportez vous-même la solution (non gérée), reliez la référence de connexion, relisez le flow, puis activez-le. Ouvrir le dossier ?"),
            ("Conv.NotAllowed", "This workflow cannot be converted:\n{0}", "Ce workflow ne peut pas être converti :\n{0}"),
            ("Conv.SelectOne", "Select one workflow: workflows are converted one at a time.", "Sélectionnez un seul workflow : les workflows sont convertis un par un."),

            ("Work.Loading", "Loading workflows…", "Chargement des workflows…"),
            ("Work.Solutions", "Loading solutions…", "Chargement des solutions…"),
            ("Work.Metadata", "Reading table metadata…", "Lecture des métadonnées…"),
            ("Work.Cancelled", "Cancelled.", "Annulé."),
            ("Work.Exported", "Audit exported:\n{0}\n\nOpen the file?", "Audit exporté :\n{0}\n\nOuvrir le fichier ?"),
            ("Error.Load", "Load workflows", "Chargement des workflows"),
            ("Error.Export", "Export", "Export"),
            ("Error.Conversion", "Conversion", "Conversion"),
        };
    }
}
