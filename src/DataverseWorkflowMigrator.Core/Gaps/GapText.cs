using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DataverseWorkflowMigrator.Core.Gaps
{
    /// <summary>
    /// French texts of the gap report. The generator writes its notes in English; each note is translated when the report
    /// (or the Manual step text of the flow) is written in French. A note without translation stays in English, never lost.
    /// </summary>
    public static class GapText
    {
        public static bool IsFrench(string? language) => string.Equals(language, "fr", StringComparison.OrdinalIgnoreCase);

        /// <summary>The note in the given language ("fr" or anything else for English).</summary>
        public static string Translate(string? language, string text)
        {
            if (!IsFrench(language) || string.IsNullOrEmpty(text)) return text;
            foreach (var (pattern, french) in Notes)
            {
                var match = pattern.Match(text);
                if (match.Success) return french(match);
            }
            return text;
        }

        /// <summary>Report headings, result labels and step kinds.</summary>
        public static string Label(string? language, string english) =>
            IsFrench(language) && Labels.TryGetValue(english, out var french) ? french : english;

        private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Gap report"] = "Rapport d'écarts",
            ["Generated flow"] = "Flow généré",
            ["delivered off, to review before use"] = "livré désactivé, à relire avant usage",
            ["Conversion rate"] = "Taux de conversion",
            ["Steps"] = "Étapes",
            ["Step"] = "Étape",
            ["Kind"] = "Type",
            ["Result"] = "Résultat",
            ["Flow action"] = "Action du flow",
            ["Notes"] = "Remarques",
            ["Behaviour differences"] = "Différences de comportement",
            ["Assumptions"] = "Hypothèses",
            ["Actions to do"] = "Actions à faire",
            ["Suggested tests"] = "Tests suggérés",
            ["Converted"] = "Converti",
            ["Partial"] = "Partiel",
            ["Not converted"] = "Non converti",
            ["Create record"] = "Créer un enregistrement",
            ["Update record"] = "Mettre à jour un enregistrement",
            ["Assign record"] = "Affecter un enregistrement",
            ["Change status"] = "Modifier le statut",
            ["Send e-mail"] = "Envoyer un e-mail",
            ["Send e-mail (template)"] = "Envoyer un e-mail (modèle)",
            ["Check condition"] = "Vérifier la condition",
            ["Wait (timeout)"] = "Attente (délai)",
            ["Wait condition"] = "Condition d'attente",
            ["Start child workflow"] = "Démarrer un workflow enfant",
            ["Stop workflow"] = "Arrêter le workflow",
            ["Custom activity"] = "Activité personnalisée",
            ["Perform action"] = "Exécuter une action",
            ["Unknown"] = "Inconnue",
        };

        private static readonly (Regex Pattern, Func<Match, string> French)[] Notes =
        {
            N(@"The status value could not be read\.", m => "La valeur du statut n'a pas pu être lue."),
            N(@"The cancel message \((.*)\) is not shown by a flow; it only appears in the run history as Cancelled\.",
                m => "Le message d'annulation (" + m.Groups[1].Value + ") n'est pas affiché par un flow : il n'apparaît que dans l'historique des exécutions, comme Annulé."),
            N(@"The child workflow (\S+) is not in this solution: convert it and import it first\.",
                m => "Le workflow enfant " + m.Groups[1].Value + " n'est pas dans cette solution : convertissez-le et importez-le d'abord."),
            N(@"Convert the child workflow (\S+) and import it before this flow: (\S+) calls its flow (\S+)\.",
                m => "Convertissez le workflow enfant " + m.Groups[1].Value + " et importez-le avant ce flow : " + m.Groups[2].Value + " appelle son flow " + m.Groups[3].Value + "."),
            N(@"The e-mail template id could not be read: set it in the InstantiateTemplate action\.",
                m => "L'identifiant du modèle d'e-mail n'a pas pu être lu : renseignez-le dans l'action InstantiateTemplate."),
            N(@"E-mail from a template: the subject and body come from the InstantiateTemplate action; check them in a test run\.",
                m => "E-mail depuis un modèle : l'objet et le corps viennent de l'action InstantiateTemplate ; vérifiez-les lors d'un test."),
            N(@"E-mail from a template: rendered by the InstantiateTemplate action; check the result in a test run\.",
                m => "E-mail depuis un modèle : rendu par l'action InstantiateTemplate ; vérifiez le résultat lors d'un test."),
            N(@"The e-mail has no To recipient: add one in the Create e-mail action\.",
                m => "L'e-mail n'a pas de destinataire À : ajoutez-en un dans l'action de création de l'e-mail."),
            N(@"Recipient (.*): its table is unknown; add it in the activity parties\.",
                m => "Destinataire " + m.Groups[1].Value + " : sa table est inconnue ; ajoutez-le dans les parties de l'activité."),
            N(@"Recipient (.*) is not converted: add it in the activity parties\.",
                m => "Destinataire " + m.Groups[1].Value + " non converti : ajoutez-le dans les parties de l'activité."),
            N(@"The Target row of the action is assumed to be the (\S+) row of the flow\.",
                m => "La ligne cible (Target) de l'action est supposée être la ligne " + m.Groups[1].Value + " du flow."),
            N(@"Input (\S+) is a row reference: set it in the action \(table and id\)\.",
                m => "L'entrée " + m.Groups[1].Value + " est une référence de ligne : renseignez-la dans l'action (table et identifiant)."),
            N(@"The wait condition reads a related row: only the row of the flow is read again by the loop; add a Get a row action in the loop for the related row\.",
                m => "La condition d'attente lit une ligne liée : seule la ligne du flow est relue par la boucle ; ajoutez une action « Obtenir une ligne » dans la boucle pour la ligne liée."),
            N(@"The timeout branch of the wait is not converted: the loop ends after 30 days at most\.",
                m => "La branche de délai de l'attente n'est pas convertie : la boucle s'arrête au bout de 30 jours au plus."),
            N(@"The parallel branches of the wait are not converted \((\d+)\): the flow only waits for the first branch\.",
                m => "Les branches parallèles de l'attente ne sont pas converties (" + m.Groups[1].Value + ") : le flow n'attend que la première branche."),
            N(@"Infinite loop: the flow updates the row that starts it, on a trigger that watches every column \((.*)\), so each run starts it again; the workflow engine stopped such loops, a flow does not\. Before turning it on, add a trigger condition or leave these columns out of the update\.",
                m => "Boucle infinie : le flow met à jour la ligne qui le déclenche, avec un déclencheur qui surveille toutes les colonnes (" + m.Groups[1].Value
                    + "), donc chaque exécution le relance ; le moteur des workflows arrêtait ces boucles, un flow ne le fait pas. Avant de l'activer, ajoutez une condition de déclenchement ou retirez ces colonnes de la mise à jour."),
            N(@"Infinite loop: the flow updates the row that starts it, on a column its trigger watches \((.*)\), so each run starts it again; the workflow engine stopped such loops, a flow does not\. Before turning it on, add a trigger condition or leave these columns out of the update\.",
                m => "Boucle infinie : le flow met à jour la ligne qui le déclenche, sur une colonne surveillée par son déclencheur (" + m.Groups[1].Value
                    + "), donc chaque exécution le relance ; le moteur des workflows arrêtait ces boucles, un flow ne le fait pas. Avant de l'activer, ajoutez une condition de déclenchement ou retirez ces colonnes de la mise à jour."),
            N(@"The flow updates the row that starts it \((.*)\), but no column its trigger watches \((.*)\): it does not start itself again\. The designer still warns that it ""may result in an infinite trigger loop""; this warning can be ignored\.",
                m => "Le flow met à jour la ligne qui le déclenche (" + m.Groups[1].Value + "), mais aucune colonne surveillée par son déclencheur (" + m.Groups[2].Value
                    + ") : il ne se relance pas. Le concepteur affiche quand même l'avertissement « may result in an infinite trigger loop » ; il peut être ignoré."),
            N(@"In a parallel wait branch of (\S+): not converted\.", m => "Dans une branche d'attente parallèle de " + m.Groups[1].Value + " : non convertie."),
            N(@"The row is read every (\d+) minutes, for 30 days at most\.",
                m => "La ligne est relue toutes les " + m.Groups[1].Value + " minutes, pendant 30 jours au plus."),
            N(@"Create the unbound Custom API (\S+) that runs the code of (\S+) \(inputs: (.*); outputs: (.*)\), then check the parameters of (\S+)\.",
                m => "Créez la Custom API non liée " + m.Groups[1].Value + " qui exécute le code de " + m.Groups[2].Value + " (entrées : " + None(m.Groups[3].Value)
                    + " ; sorties : " + None(m.Groups[4].Value) + "), puis vérifiez les paramètres de " + m.Groups[5].Value + "."),
            N(@"""(.*)"" fails when (\S+) is empty, where the workflow read an empty value: add a condition if the lookup is optional\.",
                m => "« " + m.Groups[1].Value + " » échoue quand " + m.Groups[2].Value + " est vide, là où le workflow lisait une valeur vide : ajoutez une condition si le lookup est facultatif."),
            N(@"Clearing the lookup (\S+) is not generated: set it to null in the flow\.",
                m => "Le vidage du lookup " + m.Groups[1].Value + " n'est pas généré : videz-le dans le flow."),
            N(@"The value of the lookup (\S+) \((.*)\) is not converted\.",
                m => "La valeur du lookup " + m.Groups[1].Value + " (" + m.Groups[2].Value + ") n'est pas convertie."),
            N(@"The target table of the lookup (\S+) is unknown\.", m => "La table cible du lookup " + m.Groups[1].Value + " est inconnue."),
            N(@"The navigation property of (\S+) to (\S+) is assumed to be ""(.*)""\.",
                m => "La propriété de navigation de " + m.Groups[1].Value + " vers " + m.Groups[2].Value + " est supposée être « " + m.Groups[3].Value + " »."),
            N(@"Output (\S+) of (\S+) is not available at this place of the flow\.",
                m => "La sortie " + m.Groups[1].Value + " de " + m.Groups[2].Value + " n'est pas disponible à cet endroit du flow."),
            N(@"Duration (.*) used outside a date calculation is not converted\.",
                m => "La durée " + m.Groups[1].Value + ", utilisée hors d'un calcul de date, n'est pas convertie."),
            N(@"Value not converted: (.*)\.", m => "Valeur non convertie : " + m.Groups[1].Value + "."),
            N(@"Operation (\S+) is not converted\.", m => "L'opération " + m.Groups[1].Value + " n'est pas convertie."),
            N(@"Operation (\S+) converted to a flow expression: check time zones and rounding\.",
                m => "Opération " + m.Groups[1].Value + " convertie en expression de flow : vérifiez les fuseaux horaires et les arrondis."),
            N(@"Dynamic value (.*) \(process value such as the record URL\) has no direct equivalent: build it in the flow\.",
                m => "La valeur dynamique " + m.Groups[1].Value + " (valeur de processus comme l'URL de l'enregistrement) n'a pas d'équivalent direct : construisez-la dans le flow."),
            N(@"The record of (.*) is not available in the flow\.", m => "L'enregistrement de " + m.Groups[1].Value + " n'est pas disponible dans le flow."),
            N(@"Condition ""(.*)"" is not converted: it is replaced by an always-false test to rewrite\.",
                m => "La condition « " + m.Groups[1].Value + " » n'est pas convertie : elle est remplacée par un test toujours faux, à réécrire."),
            N(@"The record to update \((.*)\) is not available in the flow\.",
                m => "L'enregistrement à mettre à jour (" + m.Groups[1].Value + ") n'est pas disponible dans le flow."),
            N(@"Metadata of (\S+) not found: entity set name guessed as ""(.*)""\.",
                m => "Métadonnées de " + m.Groups[1].Value + " introuvables : nom du jeu d'entités supposé « " + m.Groups[2].Value + " »."),
            N(@"The workflow was real-time \(synchronous, in the save transaction\); the flow is asynchronous: it runs after the save, cannot block it nor roll it back, and users do not see its changes immediately on the form\.",
                m => "Le workflow était en temps réel (synchrone, dans la transaction d'enregistrement) ; le flow est asynchrone : il s'exécute après l'enregistrement, ne peut ni le bloquer ni l'annuler, et les utilisateurs ne voient pas ses modifications tout de suite dans le formulaire."),
            N(@"The workflow ran before the operation \(pre-operation\): its updates of the row were part of the same save; the flow updates the row again afterwards\.",
                m => "Le workflow s'exécutait avant l'opération (pré-opération) : ses modifications de la ligne faisaient partie du même enregistrement ; le flow met la ligne à jour une seconde fois, après."),
            N(@"Check that the process does not need to be synchronous; otherwise a C# plug-in is the right target\.",
                m => "Vérifiez que le processus n'a pas besoin d'être synchrone ; sinon, un plug-in C# est la bonne cible."),
            N(@"The workflow was started (.*); the flow has a manual trigger with the row id: run it from the flow list, from another flow \(""Run a Child Flow""\) or from a button\.",
                m => "Le workflow était démarré " + m.Groups[1].Value.Replace("on demand", "à la demande").Replace(" or ", " ou ").Replace("as a child workflow", "comme workflow enfant")
                    + " ; le flow a un déclencheur manuel avec l'identifiant de la ligne : lancez-le depuis la liste des flows, depuis un autre flow (« Exécuter un flow enfant ») ou depuis un bouton."),
            N(@"Both run asynchronously, but the flow is started by a webhook trigger and has its own quotas and request limits\.",
                m => "Les deux s'exécutent en asynchrone, mais le flow est démarré par un déclencheur webhook et a ses propres quotas et limites de requêtes."),
            N(@"The workflow could also be started on demand or as a child workflow; the flow only runs on its Dataverse trigger\. Create a separate flow with a manual trigger if that use is still needed\.",
                m => "Le workflow pouvait aussi être démarré à la demande ou comme workflow enfant ; le flow ne s'exécute que sur son déclencheur Dataverse. Créez un flow séparé avec un déclencheur manuel si cet usage est encore utile."),
            N(@"A flow run lasts at most 30 days: a Delay until a later date fails, where the workflow waited\. Waits on a date column that is empty fail too, where the workflow waited forever\.",
                m => "Une exécution de flow dure 30 jours au plus : une attente jusqu'à une date plus lointaine échoue, là où le workflow attendait. Une attente sur une colonne date vide échoue aussi, là où le workflow attendait indéfiniment."),
            N(@"A Stop step ends the flow before its response: a parent flow calling it with ""Run a Child Flow"" then sees the call fail or cancelled\.",
                m => "Une étape Arrêter termine le flow avant sa réponse : un flow parent qui l'appelle avec « Exécuter un flow enfant » voit alors l'appel échouer ou être annulé."),
            N(@"Security context: the workflow ran as (the calling user|its owner); the flow runs as (.*) \(trigger setting ""Run as""\)\.",
                m => "Contexte de sécurité : le workflow s'exécutait sous " + (m.Groups[1].Value == "its owner" ? "son propriétaire" : "l'utilisateur appelant")
                    + " ; le flow s'exécute sous " + RunAs(m.Groups[2].Value) + " (paramètre « Exécuter en tant que » du déclencheur)."),
            N(@"History: runs appear in the flow run history, no longer in the system jobs\.",
                m => "Historique : les exécutions apparaissent dans l'historique du flow, plus dans les tâches système."),
            N(@"Order of execution is not guaranteed between several flows or workflows on the same event\.",
                m => "L'ordre d'exécution n'est pas garanti entre plusieurs flows ou workflows sur le même événement."),
            N(@"The workflow started on any column change; the flow does too \(no filtering columns\): consider adding some\.",
                m => "Le workflow démarrait sur toute modification de colonne ; le flow aussi (pas de colonnes de filtrage) : envisagez d'en ajouter."),
            N(@"Run as: (.*?) \((closest to the workflow setting|chosen)\)\.",
                m => "Exécuter en tant que : " + RunAs(m.Groups[1].Value) + (m.Groups[2].Value == "chosen" ? " (choisi)." : " (au plus proche du paramètre du workflow).")),
            N(@"Import the solution, then bind the connection reference (\S+) to a Dataverse connection\.",
                m => "Importez la solution, puis reliez la référence de connexion " + m.Groups[1].Value + " à une connexion Dataverse."),
            N(@"Check licences before turning the flow on: .*",
                m => "Vérifiez les licences avant d'activer le flow : le connecteur Dataverse est Premium, le propriétaire du flow a donc besoin de Power Automate Premium "
                    + "ou d'une licence qui le couvre (par exemple une licence Dynamics 365 pour les flows dans le contexte de ses applications)."),
            N(@"Open the flow in the designer and handle every ""Manual_step"" action and every partial step listed above\.",
                m => "Ouvrez le flow dans le concepteur et traitez chaque action « Manual_step » et chaque étape partielle listée ci-dessus."),
            N(@"Test the flow in a development environment, then turn it on and deactivate the original workflow \(never both at once\)\.",
                m => "Testez le flow dans un environnement de développement, puis activez-le et désactivez le workflow d'origine (jamais les deux en même temps)."),
            N(@"Create a row in the (\S+) table and check every column the flow sets\.",
                m => "Créez une ligne dans la table " + m.Groups[1].Value + " et vérifiez chaque colonne renseignée par le flow."),
            N(@"Update a row of the (\S+) table( \((.*)\))?, then change another column and check the flow does not run\.",
                m => "Modifiez une ligne de la table " + m.Groups[1].Value + m.Groups[2].Value + ", puis modifiez une autre colonne et vérifiez que le flow ne s'exécute pas."),
            N(@"Delete a row of the (\S+) table and check the flow run\.", m => "Supprimez une ligne de la table " + m.Groups[1].Value + " et vérifiez l'exécution du flow."),
            N(@"Run the flow with the id of a row of the (\S+) table and check every column it sets\.",
                m => "Lancez le flow avec l'identifiant d'une ligne de la table " + m.Groups[1].Value + " et vérifiez chaque colonne qu'il renseigne."),
            N(@"(\S+), branch (\d+): (.*) → expect (.*)\.",
                m => m.Groups[1].Value + ", branche " + m.Groups[2].Value + " : "
                    + (m.Groups[3].Value == "none of the conditions above is true" ? "aucune des conditions précédentes n'est vraie" : m.Groups[3].Value)
                    + " → attendu : " + (m.Groups[4].Value == "no action" ? "aucune action" : m.Groups[4].Value) + "."),
            N(@"Run the original workflow and the flow on the same data and compare the rows column by column\.",
                m => "Exécutez le workflow d'origine et le flow sur les mêmes données et comparez les lignes colonne par colonne."),
            N(@"A condition could not be read completely\.", m => "Une condition n'a pas pu être lue entièrement."),
            N(@"Wait condition: converted to a loop that reads the row again until the condition is met\.",
                m => "Condition d'attente : convertie en boucle qui relit la ligne jusqu'à ce que la condition soit remplie."),
            N(@"Child workflow: its id could not be read\.", m => "Workflow enfant : son identifiant n'a pas pu être lu."),
            N(@"Custom workflow activity (\S+): the flow calls a Custom API to create with its code\.",
                m => "Activité de workflow personnalisée " + m.Groups[1].Value + " : le flow appelle une Custom API à créer avec son code."),
            N(@"Activity (\S+) is not recognised\.", m => "L'activité " + m.Groups[1].Value + " n'est pas reconnue."),
            N(@"Step kind not handled\.", m => "Type d'étape non pris en charge."),
            N(@"A value could not be read\.", m => "Une valeur n'a pas pu être lue."),
            N(@"Inside a step that is not converted \((\S+)\)\.", m => "Dans une étape non convertie (" + m.Groups[1].Value + ")."),
            N(@"The workflow XAML could not be read: (.*)", m => "Le XAML du workflow n'a pas pu être lu : " + m.Groups[1].Value),
            N(@"MANUAL STEP (.*)", m => "ÉTAPE MANUELLE " + m.Groups[1].Value),
        };

        private static (Regex, Func<Match, string>) N(string pattern, Func<Match, string> french) =>
            (new Regex("^" + pattern + "$", RegexOptions.Singleline | RegexOptions.CultureInvariant), french);

        private static string None(string list) => list == "none" ? "aucune" : list;

        private static string RunAs(string english)
        {
            switch (english)
            {
                case "the user who made the change": return "l'utilisateur à l'origine de la modification";
                case "the owner of the row": return "le propriétaire de la ligne";
                case "the owner of the flow": return "le propriétaire du flow";
                default: return english;
            }
        }
    }
}
