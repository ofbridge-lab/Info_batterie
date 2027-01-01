using System;

namespace OfbridgeLab.Battery.Engine.Sources
{
    /// <summary>
    /// Action « Performances élevées » du moteur 2.7.000. Désactivée par défaut dans le pilote (option --enable-power-plan-actions),
    /// comme la 0.1.9 (-EnablePowerPlanActions). Aucune élévation demandée.
    /// </summary>
    public static class PowerPlan
    {
        public const string TemplateGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";   // modèle Windows « Performances élevées »
        public const string DestGuid = "11111111-2222-3333-4444-555555555555";       // copie visible dédiée (activation idempotente)

        /// <summary>Active la copie, en la créant depuis le modèle si elle est absente. Retourne le schéma actif. Lève en cas d'échec.</summary>
        public static string ActivateHighPerformance()
        {
            // 1) tenter d'activer notre copie (si déjà créée lors d'un précédent clic)
            var e = PowerCfgReport.Run("-setactive " + DestGuid);
            if (e.Length > 0)
            {
                // 2) copie absente → la créer depuis le modèle, puis activer
                var dup = PowerCfgReport.Run("-duplicatescheme " + TemplateGuid + " " + DestGuid);
                var e2 = PowerCfgReport.Run("-setactive " + DestGuid);
                if (e2.Length > 0) throw new InvalidOperationException(dup + "\n" + e2);
            }
            return PowerCfgReport.Run("-getactivescheme");
        }
    }
}
