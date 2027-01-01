using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OfbridgeLab.Battery.Engine.Sources;
using static OfbridgeLab.Battery.Engine.Tests.Fixtures;

namespace OfbridgeLab.Battery.Engine.Tests
{
    [TestClass]
    public class AnalyzerTests
    {
        static BatteryAnalysis Run(string xml, string html = HtmlHeader, StartupSnapshot wmi = null, Func<string, SharedReference> shared = null)
        {
            return BatteryAnalyzer.Analyze(ReportParser.Parse(html, xml), wmi ?? Wmi(), shared);
        }

        [TestMethod]
        public void CapaciteOrigineFiable_SanteMesuree_VerdictBonne()
        {
            var a = Run(Xml(new[] { Batt("BAT1", "SMP", "50000", "45000", "120") },
                            new[] { Entry("2024-01-01", 50000, 49000), Entry("2024-06-01", 50000, 45000) }));
            Assert.AreEqual(90.0, a.Health);
            Assert.IsFalse(a.HealthEstimated);
            Assert.AreEqual(50000, a.RefCap);
            Assert.AreEqual("120", a.Cycles);
            Assert.AreEqual("90 %", a.HealthValueText);
            var v = a.GetVerdict();
            Assert.AreEqual("BONNE", v.Text);
            Assert.AreEqual(Severity.Success, v.Severity);
            Assert.AreEqual("Bonne", BatteryAnalysis.BadgeText(v.Text));
            Assert.IsNull(a.HealthTip());
        }

        [TestMethod]
        public void HpSpectre_FirmwareRecopieLaCapacite_ReferenceAuPlusHautReleve()
        {
            // Cas mesuré (24/11/2026) : DesignCapacity = FullChargeCapacity et varie dans l'historique ; plus haut relevé 58 965 mWh.
            var a = Run(Xml(new[] { Batt("Primary", "HP", "51005", "51005", "0") },
                            new[] { Entry("2024-01-26", 58965, 58965), Entry("2025-03-01", 52000, 52000), Entry("2026-11-20", 51005, 51005) }));
            Assert.IsTrue(a.DesignVaries);
            Assert.IsTrue(a.HealthEstimated);
            Assert.AreEqual(58965, a.RefCap);
            Assert.AreEqual(86.5, a.Health);
            Assert.AreEqual("\u2264 86,5 %", a.HealthValueText);
            Assert.AreEqual("Borne estimée à l'ouverture", a.HealthCaption);
            Assert.AreEqual(new DateTime(2024, 1, 26), a.HealthRefDate.Value.Date);
            var v = a.GetVerdict();
            Assert.AreEqual("À CONFIRMER", v.Text);
            Assert.AreEqual(Severity.Info, v.Severity);
            StringAssert.Contains(v.Tip, "Tester l'autonomie réelle");
            var tip = a.HealthTip();
            StringAssert.StartsWith(tip, "SANTÉ ESTIMÉE");
            StringAssert.Contains(tip, "Usure : au moins 13,5 %");
            StringAssert.Contains(tip, "Santé réelle : au plus 86,5 %");
            StringAssert.Contains(a.CapText(), "Usine : inconnue (firmware)");
        }

        [TestMethod]
        public void SanteEstimee_EntreSoixanteEtQuatreVingts_UseeAuMinimum()
        {
            var a = Run(Xml(new[] { Batt("Primary", "HP", "40000", "40000", "0") },
                            new[] { Entry("2024-01-01", 57000, 57000), Entry("2026-01-01", 40000, 40000) }));
            Assert.AreEqual(70.2, a.Health);
            var v = a.GetVerdict();
            Assert.AreEqual("USÉE", v.Text);
            StringAssert.Contains(v.Tip, "Usée au minimum");
        }

        [TestMethod]
        public void SanteMesuree_SousSoixante_ARemplacer()
        {
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "25000", "800") }));
            Assert.AreEqual(50.0, a.Health);
            Assert.AreEqual("À REMPLACER", a.GetVerdict().Text);
            Assert.AreEqual("À remplacer", BatteryAnalysis.BadgeText("À REMPLACER"));
        }

        [TestMethod]
        public void ReferencePartagee_PlusHauteQueLHistorique_EstRetenue()
        {
            var id = new SystemIdentity { Manufacturer = "HP", Model = "Spectre", BiosSerial = "5CD123" };
            var wmi = Wmi(); wmi.Identity = id;
            string askedKey = null;
            var a = Run(Xml(new[] { Batt("Primary", "HP", "51005", "51005", "0") },
                            new[] { Entry("2025-01-01", 55000, 55000), Entry("2026-01-01", 51005, 51005) }),
                        wmi: wmi,
                        shared: key => { askedKey = key; return new SharedReference { MWh = 60000, Date = new DateTime(2023, 5, 1) }; });
            Assert.IsNotNull(askedKey);
            Assert.AreEqual(60000, a.RefCap);
            Assert.AreEqual(new DateTime(2023, 5, 1), a.HealthRefDate);
            Assert.AreEqual(85.0, a.Health);
        }

        [TestMethod]
        public void CleHistorique_Sha256DesChampsNormalises_SansSerieEnClair()
        {
            var id = new SystemIdentity { Manufacturer = " hp ", Model = "Spectre   x360", BiosSerial = "5cd123" };
            var b = new BatteryInfo { RawId = "Primary", RawMfg = "Hp", RawSerial = " sn  1 " };
            var key = BatteryAnalyzer.HistoryKey(id, b);
            string expected;
            using (var sha = SHA256.Create())
                expected = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes("HP|SPECTRE X360|5CD123|PRIMARY|HP|SN 1")).Select(x => x.ToString("x2")));
            Assert.AreEqual(expected, key);
            Assert.AreEqual(64, key.Length);
            Assert.IsFalse(key.Contains("5CD123"));
            Assert.IsNull(BatteryAnalyzer.HistoryKey(new SystemIdentity { Manufacturer = "X", Model = "Y", BiosSerial = "To be filled by O.E.M." }, b));
            Assert.IsNull(BatteryAnalyzer.HistoryKey(new SystemIdentity { Manufacturer = "X", Model = "Y", BiosSerial = "" }, b));
            Assert.IsNull(BatteryAnalyzer.HistoryKey(null, b));
        }

        [TestMethod]
        public void FirmwareMuet_CyclesEstimes_ParEnergieConsommee()
        {
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "48000", "0") },
                            new[] { Entry("2024-01-01", 50000, 50000, 30000, 20000), Entry("2024-02-01", 50000, 50000, 40000, 35000), Entry("2024-03-01", 50000, 48000, 0, 0) }));
            Assert.IsTrue(a.CyclesEstimated);
            Assert.AreEqual(2, a.CyclesEst);                       // 1 + 1,5 = 2,5 → au moins 2
            Assert.AreEqual(125000, a.CyclesEnergy);
            Assert.AreEqual("\u2265 2 depuis le 01/01/2024", a.Cycles);
            var rows = BatteryAnalysis.ToRows(a.CapText());
            var cyc = rows.Single(r => r.Label == "Cycles");
            Assert.AreEqual("\u2265 2", cyc.Value);
            Assert.AreEqual("depuis le 01/01/2024", cyc.Note);
            StringAssert.Contains(a.CyclesTip(), "Cycles : au moins 2");
        }

        [TestMethod]
        public void ChangementConfirme_CapaciteRemonte_LesCyclesRepartentDeZero()
        {
            // 40 000 → 50 000 mWh (+25 %) au drapeau : batterie neuve
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "50000", "0") },
                            new[] { Entry("2024-01-01", 50000, 40000, 500000, 0), Entry("2025-01-01", 50000, 50000, 25000, 0, changed: 1) }));
            Assert.AreEqual("< 1 depuis le 01/01/2025", a.Cycles);
            Assert.IsTrue(a.CyclesBattChanged);
            StringAssert.Contains(a.CyclesTip(), "(batterie changée ou reconnectée)");
        }

        [TestMethod]
        public void DrapeauSansSaut_Reconnexion_LesCyclesContinuent()
        {
            // Capacité identique de part et d'autre du drapeau : déconnexion, pas un remplacement
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "50000", "0") },
                            new[] { Entry("2024-01-01", 50000, 50000, 500000, 0), Entry("2025-01-01", 50000, 50000, 25000, 0, changed: 1) }));
            Assert.AreEqual("≥ 10 depuis le 01/01/2024", a.Cycles);   // 10 + 0,5
            Assert.IsFalse(a.CyclesBattChanged);
        }

        [TestMethod]
        public void DrapeauAvecBaisseSeule_RelevePartiel_LesCyclesContinuent()
        {
            // 50 000 → 20 000 mWh : relevé partiel possible, une baisse ne confirme pas un remplacement
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "50000", "0") },
                            new[] { Entry("2024-01-01", 50000, 50000, 500000, 0), Entry("2025-01-01", 50000, 20000, 20000, 0, changed: 1) }));
            Assert.IsFalse(a.CyclesBattChanged);
            Assert.AreEqual("≥ 11 depuis le 01/01/2024", a.Cycles);   // 10 + 1
        }

        [TestMethod]
        public void ReleveParTiel_EcarteDesCalculs_GardeSurLaCourbe()
        {
            // Le 15/01 la batterie n'était présente qu'une partie du jour : capacités moyennées (15 000 au lieu de 50 000)
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "48500", "0") },
                            new[] { Entry("2024-01-01", 50000, 50000, 40000, 0), Entry("2024-01-15", 15000, 15000, 30000, 0),
                                    Entry("2024-01-29", 50000, 49000, 40000, 0), Entry("2024-02-12", 50000, 48500, 40000, 0) }));
            Assert.AreEqual(1, a.PartialCount);
            Assert.AreEqual(4, a.Wear.Count);                       // visible sur la courbe
            Assert.IsTrue(a.Wear[1].Partial);
            Assert.IsFalse(a.DesignVaries);                         // le relevé partiel ne fait pas « varier » la capacité d'origine
            Assert.AreEqual(0, a.WearDrops.Count);                  // 50 000 → 15 000 n'est pas une chute brutale
            Assert.AreEqual(50000, a.WearRef);
            // cycles : 40 000 / 50 000 + 40 000 / 49 000 + 40 000 / 48 500 (le relevé partiel est ignoré)
            Assert.AreEqual(2, a.CyclesEst);
            StringAssert.Contains(a.WearReferenceText, "dont 1 partiel");
            StringAssert.Contains(BatteryAnalysis.WearPointTip(a.Wear[1]), "RELEVÉ PARTIEL");
        }

        [TestMethod]
        public void DeuxRelevesSeulement_PasDeMediane_AucunEcarte()
        {
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "45000", "0") },
                            new[] { Entry("2024-01-01", 50000, 50000), Entry("2024-02-01", 15000, 15000) }));
            Assert.AreEqual(0, a.PartialCount);
        }

        [TestMethod]
        public void MultiBatterie_CapaciteManquante_TotalIncomplet_SanteNonCalculable()
        {
            var a = Run(Xml(new[] { Batt("B1", "A", "30000", "27000", "100"), Batt("B2", "B", "20000", "", "0") }), wmi: Wmi(2));
            Assert.AreEqual(2, a.NbBatt);
            Assert.IsNull(a.Health);
            Assert.IsNull(a.GetVerdict());
            Assert.AreEqual("100 / n.c.", a.Cycles);
            var cap = a.CapText();
            StringAssert.Contains(cap, "Actuelle (tot.) : incomplet");
            StringAssert.Contains(cap, "Détail act. : " + Fmt.N0(27000) + " / ?");
            Assert.AreEqual("Fiche technique \u00B7 2 batt.", a.FicheTitle);
        }

        [TestMethod]
        public void RepliWmi_AppariementParNom()
        {
            var wmi = Wmi(2);
            wmi.StaticData.Add(new StaticDataRow { DeviceName = "AUTRE", InstanceName = "I0", DesignedCapacity = 11111 });
            wmi.StaticData.Add(new StaticDataRow { DeviceName = "b2 ", InstanceName = "I1", DesignedCapacity = 40000 });
            wmi.FullCharged.Add(new FullChargedRow { InstanceName = "i1", FullChargedCapacity = 36000 });
            var a = Run(Xml(new[] { Batt("B1", "A", "30000", "27000", "100"), Batt("B2", "B", "", "", "0") }), wmi: wmi);
            var b2 = a.Batteries[1];
            Assert.AreEqual(40000, b2.DesignCap);
            Assert.AreEqual(36000, b2.FullCap);
            Assert.AreEqual(90.0, b2.Health);
        }

        [TestMethod]
        public void SansRapportXml_BatteriesGeneriques_EtAucuneBatterie()
        {
            var a = Run(null, "", Wmi(0));
            Assert.AreEqual(1, a.NbBatt);
            Assert.AreEqual("Batterie 1", a.Batteries[0].Name);
            Assert.AreEqual(Fmt.Dash, a.Batteries[0].Mfg);
            Assert.IsNull(a.Health);
            Assert.IsTrue(a.NoBattery);
            Assert.AreEqual("Unknown Device", a.SystemModel);
            Assert.AreEqual("Aucune batterie détectée par Windows.", a.HealthMissingMessage);
        }

        [TestMethod]
        public void ModeleAffiche_HpEnDouble_Corrige()
        {
            Assert.AreEqual("HP Spectre x360", ReportParser.DisplayModel("HP HP Spectre x360"));
            Assert.AreEqual("HPE Server", ReportParser.DisplayModel("HPE Server"));
            Assert.AreEqual("HP Spectre x360 Convertible 13-w0XX", Run(Xml(new string[0])).DisplayModel);
        }

        [TestMethod]
        public void Tension_NominaleParPortableBattery_ActuelleParWin32()
        {
            var wmi = Wmi(); wmi.PortableDesignVoltages.Add(11550);
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "45000", "5") }), wmi: wmi);
            Assert.AreEqual(11550, a.NominalMv);
            var fiche = a.FicheText(a.InitialVoltNowMv);
            StringAssert.Contains(fiche, "Tension nominale : 11,55 V");
            StringAssert.Contains(fiche, "Tension actuelle : 12,34 V");
        }

        [TestMethod]
        public void Usure_ChuteConfirmee_EtBruitDeJaugeIgnore()
        {
            var hist = new[]
            {
                Entry("2024-03-01", 50000, 50000), Entry("2024-03-05", 50000, 44500),   // bruit : 100 → 89 puis remonte
                Entry("2024-03-10", 50000, 46500), Entry("2024-03-15", 50000, 49000),
                Entry("2025-01-01", 50000, 48000), Entry("2025-01-20", 50000, 42000),   // vraie chute : 96 → 84, confirmée
                Entry("2025-02-01", 50000, 42500), Entry("2025-03-01", 50000, 42000),
            };
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "42000", "300") }, hist));
            Assert.IsTrue(a.WearOK);
            Assert.AreEqual(50000, a.WearRef);
            Assert.AreEqual(1, a.WearDrops.Count);
            Assert.AreEqual(new DateTime(2025, 1, 20), a.WearDrops[0].To.Date);
            StringAssert.StartsWith(a.WearDropText, "\u25BC Chute brutale : 01/01/2025 → 20/01/2025 (-12 pts)");
            Assert.AreEqual("8 relevés depuis le 01/03/2024", a.WearDetail);
        }

        [TestMethod]
        public void ConsommationHabituelle_SessionsActivesSurBatterie()
        {
            // 2 h actives sur batterie, 20 000 mWh → 10 W. Les sessions sur secteur et en veille sont ignorées.
            const long hour = 36000000000;
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "45000", "5") }, null,
                            new[] { Usage(0, "Active", hour, 12000), Usage(0, "Active", hour, 8000), Usage(1, "Active", hour, 99999), Usage(0, "Suspend", hour, 500) }));
            Assert.AreEqual(10000, a.TypicalMw, 0.001);
            StringAssert.Contains(a.TypicalInfo, "sur 2,0 h de batterie");
        }

        [TestMethod]
        public void Timeline_TroisDerniersJours_TypesEtFinEstimee()
        {
            var html = HtmlHeader + "<table>" +
                Row("2026-11-27", "08:00:00", "Active", "AC", "50 %") +
                Row("2026-11-28", "08:00:00", "Active", "AC", "50 %") +
                Row("2026-11-29", "08:00:00", "Active", "Battery", "80 %") +
                Row("", "12:00:00", "Suspended", "Battery", "60 %") +
                Row("", "23:50:00", "Active", "???", "40 %") +
                Row("2026-11-30", "09:00:00", "Active", "AC", "35 %") +
                // Tableau « Battery usage » : une DURÉE à la place de class="acdc" → jamais pris pour une ligne d'usage
                "<tr><td class=\"dateTime\"><span class=\"date\">2026-12-01</span> <span class=\"time\">10:00:00</span></td><td class=\"state\">Active</td><td class=\"dc\">0:10:00</td><td>1 %</td></tr>" +
                "</table>";
            var a = Run(Xml(new[] { Batt("B", "X", "50000", "45000", "5") }), html);
            Assert.AreEqual(3, a.Timeline.Count);
            Assert.AreEqual(new DateTime(2026, 11, 28), a.Timeline[0].Date);
            var d29 = a.Timeline[1];
            Assert.AreEqual(3, d29.Segments.Count);
            Assert.AreEqual(SegmentKind.Battery, d29.Segments[0].Kind);
            Assert.AreEqual(SegmentKind.Suspended, d29.Segments[1].Kind);
            Assert.AreEqual(SegmentKind.Unknown, d29.Segments[2].Kind);
            Assert.AreEqual(8.0 / 24, d29.Segments[0].StartFraction, 1e-9);
            Assert.AreEqual(4.0 / 24, d29.Segments[0].WidthFraction, 1e-9);
            StringAssert.Contains(d29.Segments[0].Tip, "Durée : 4h 0min");
            // Dernier événement : +15 min, coupé à minuit → 10 min, « fin estimée »
            StringAssert.Contains(d29.Segments[2].Tip, "Durée : 10min (fin estimée)");
            StringAssert.Contains(d29.Segments[2].Tip, "23:50:00 - 00:00:00");
        }

        [TestMethod]
        public void LignesInfo_LibelleValeurEtNote()
        {
            var rows = BatteryAnalysis.ToRows("\u2022 Fabricant : HP\n\u2022 Tension actuelle : 12,34 V\n\n\u2022 Batteries : 2   \u00B7   12,34 V");
            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual("Tension actuelle", rows[1].Label);
            Assert.AreEqual("12,34 V", rows[1].Value);
            Assert.AreEqual("2   \u00B7   12,34 V", rows[2].Value);
        }

        [TestMethod]
        public void Formats_IdentiquesAuMoteurPowerShell()
        {
            Assert.AreEqual("12,90 V", Fmt.Volt(12900));
            Assert.AreEqual(Fmt.Dash, Fmt.Volt(0));
            Assert.AreEqual("N/D", Fmt.Percent(null));
            Assert.AreEqual("86,5 %", Fmt.Percent(86.5));
            Assert.AreEqual("100 %", Fmt.Percent(100));
            Assert.AreEqual("3 h 05", Fmt.Duration(3 + 5 / 60.0));
            Assert.IsNull(Fmt.Duration(25));
            Assert.IsNull(Fmt.Duration(0));
            Assert.AreEqual(0, Fmt.XmlInt("-5"));
            Assert.AreEqual(Fmt.Dash, Fmt.XmlText(" - "));
            Assert.AreEqual("Se décharge sur secteur", Fmt.Sentence("SE DÉCHARGE SUR SECTEUR"));
        }

        [TestMethod]
        public void FichierPartage_LectureTolerante()
        {
            var best = new SharedReference();
            SharedHistoryReader.ReadJson("{\"schema\":\"ofbridge.battery-history/1\",\"batteries\":{\"ABC\":[{\"referenceMWh\":51000,\"referenceDate\":\"2024-01-26\"},{\"referenceMWh\":58965.0,\"referenceDate\":\"2024-02-01\"}],\"autre\":[{\"referenceMWh\":99999}]}}", "abc", best);
            Assert.AreEqual(58965, best.MWh);
            Assert.AreEqual(new DateTime(2024, 2, 1), best.Date);

            var none = new SharedReference();
            SharedHistoryReader.ReadJson("{\"schema\":\"autre/1\",\"batteries\":{\"abc\":[{\"referenceMWh\":70000}]}}", "abc", none);
            Assert.AreEqual(0, none.MWh);
            Assert.AreEqual(0, SharedHistoryReader.Read("abc", new[] { @"Z:\inexistant\batterie-historique.json" }).MWh);
            Assert.AreEqual(0, SharedHistoryReader.Read(null, new string[0]).MWh);
        }
    }
}
