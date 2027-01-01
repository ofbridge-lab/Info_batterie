using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace OfbridgeLab.Battery.Engine.Sources
{
    /// <summary>
    /// Lecture du fichier partagé avec CyclObs (contrat ofbridge.battery-history/1, CyclObs écrit, Battery Monitor lit).
    /// Référence d'une clé = MAXIMUM des referenceMWh de ses entrées, dans les deux emplacements.
    /// Lecture tolérante : fichier absent ou invalide = aucune référence, jamais un échec. Battery Monitor n'écrit pas ce fichier.
    /// Les clés inconnues sont ignorées (évolutions additives du contrat).
    /// </summary>
    public static class SharedHistoryReader
    {
        public const string Schema = "ofbridge.battery-history/1";

        #pragma warning disable 0649 // champs remplis par le désérialiseur
        [DataContract]
        sealed class FileDto
        {
            [DataMember(Name = "schema")] public string SchemaName;
            [DataMember(Name = "batteries")] public Dictionary<string, List<EntryDto>> Batteries;
        }

        [DataContract]
        sealed class EntryDto
        {
            [DataMember(Name = "referenceMWh")] public double? ReferenceMWh;
            [DataMember(Name = "referenceDate")] public string ReferenceDate;
        }
        #pragma warning restore 0649

        public static IEnumerable<string> DefaultPaths(string applicationDirectory)
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OfbridgeLab", "Batterie", "batterie-historique.json");
            if (!string.IsNullOrEmpty(applicationDirectory))
                yield return Path.Combine(applicationDirectory, "Historique", "batterie-historique.json");
        }

        public static SharedReference Read(string key, IEnumerable<string> paths)
        {
            var best = new SharedReference();
            if (string.IsNullOrEmpty(key)) return best;
            foreach (var p in paths)
            {
                try
                {
                    if (!File.Exists(p)) continue;
                    ReadJson(File.ReadAllText(p, Encoding.UTF8), key, best);
                }
                catch { }
            }
            return best;
        }

        /// <summary>Met à jour <paramref name="best"/> avec les entrées de la clé trouvées dans <paramref name="json"/>.</summary>
        public static void ReadJson(string json, string key, SharedReference best)
        {
            FileDto dto;
            var ser = new DataContractJsonSerializer(typeof(FileDto), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes((json ?? "").TrimStart('﻿'))))
                dto = (FileDto)ser.ReadObject(ms);
            if (dto == null || !string.Equals(dto.SchemaName, Schema, StringComparison.OrdinalIgnoreCase) || dto.Batteries == null) return;
            // Clé insensible à la casse (comme l'accès aux propriétés PowerShell)
            var entries = dto.Batteries.Where(kv => string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)).SelectMany(kv => kv.Value ?? new List<EntryDto>());
            foreach (var e in entries)
            {
                if (e == null || !e.ReferenceMWh.HasValue) continue;
                var d = e.ReferenceMWh.Value;
                // Get-XmlInt : seul un entier strictement positif compte (51500.0 est accepté, 51500.5 non)
                long v = (d == Math.Truncate(d) && d > 0 && d < long.MaxValue) ? (long)d : 0;
                if (v > best.MWh)
                {
                    best.MWh = v;
                    best.Date = Fmt.ParseDate(e.ReferenceDate);
                }
            }
        }
    }
}
