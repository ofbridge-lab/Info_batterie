using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OfbridgeLab.Battery.Engine.Tests
{
    /// <summary>3.0.004 : charge bloquée, batterie non détectée, déconnexions (cas réel : Asus ZenBook UX325EA, 01/12/2026).</summary>
    [TestClass]
    public class UsageAlertsTests
    {
        const long Unknown = -2147483648;

        static List<FullChargedRow> Fc(long full = 50000) { return new List<FullChargedRow> { new FullChargedRow { InstanceName = "BAT0", FullChargedCapacity = full } }; }

        static StatusReading St(long remaining, bool ac, bool charging = false, long? chg = Unknown)
        {
            return new StatusReading { InstanceName = "BAT0", RemainingCapacity = remaining, PowerOnline = ac, Charging = charging, ChargeRate = chg, DischargeRate = Unknown, Voltage = 12000 };
        }

        sealed class Clock { public DateTime Now = new DateTime(2026, 12, 1, 19, 32, 0); public DateTime Get() { return Now; } }

        static RawUsageEntry U(string t, string type, int ac, long c, long f)
        {
            return new RawUsageEntry { LocalTimestamp = t, EntryType = type, Ac = ac.ToString(), ChargeCapacity = c > 0 ? c.ToString() : "", FullChargeCapacity = f > 0 ? f.ToString() : "" };
        }

        /// <summary>Forme du « Recent usage » du ZenBook : 45 % figés, batterie absente par moments, une lecture à 255 %.</summary>
        static List<RawUsageEntry> ZenBook()
        {
            return new List<RawUsageEntry>
            {
                U("2026-11-24T19:34:00", "Active", 1, 7654, 17030),
                U("2026-11-25T01:36:03", "Active", 1, 7654, 17030),
                U("2026-11-25T12:02:00", "Suspend", 0, 7654, 17030),
                U("2026-11-26T07:17:15", "BatteryChanged", 1, 0, 0),
                U("2026-11-26T07:17:15", "Active", 1, 0, 0),
                U("2026-11-27T02:48:46", "BatteryChanged", 1, 7654, 17030),
                U("2026-11-27T07:09:41", "Suspend", 0, 43421, 17030),
                U("2026-11-27T07:10:00", "Active", 1, 7654, 17030),
                U("2026-11-30T20:22:06", "ConnectedStandby", 1, 7654, 17030),
                U("2026-12-01T10:41:19", "BatteryChanged", 1, 0, 0),
                U("2026-12-01T12:56:49", "Active", 1, 7654, 17030),
                U("2026-12-01T17:19:50", "BatteryChanged", 1, 0, 0),
                U("2026-12-01T17:22:34", "Active", 1, 0, 0),
                U("2026-12-01T19:32:22", "ReportGenerated", 1, 0, 0),
            };
        }

        [TestMethod]
        public void Historique_ZenBook_ChargeFigeeDeconnexionsDernierePresence()
        {
            var a = UsageAlerts.FromRecentUsage(ZenBook());
            Assert.AreEqual(45, a.StallPercent);
            Assert.AreEqual(new DateTime(2026, 11, 24, 19, 34, 0), a.StallSince);
            Assert.AreEqual(4, a.Disconnects);
            Assert.IsTrue(a.HasDisconnects);
            Assert.AreEqual(new DateTime(2026, 12, 1, 12, 56, 49), a.LastSeen, "la lecture à 255 % est ignorée");
            Assert.AreEqual(45, a.LastSeenPercent);
        }

        [TestMethod]
        public void Historique_SurBatterieOuCapaciteQuiVarie_PasDeChargeFigee()
        {
            var onBatt = UsageAlerts.FromRecentUsage(new List<RawUsageEntry>
            {
                U("2026-11-30T08:00:00", "Active", 1, 30000, 50000),
                U("2026-11-30T15:00:00", "Active", 0, 30000, 50000),
            });
            Assert.IsNull(onBatt.StallPercent, "dernier relevé sur batterie");
            var moving = UsageAlerts.FromRecentUsage(new List<RawUsageEntry>
            {
                U("2026-11-30T08:00:00", "Active", 1, 30000, 50000),
                U("2026-11-30T15:00:00", "Active", 1, 30500, 50000),
            });
            Assert.IsNull(moving.StallPercent);
            var shortRun = UsageAlerts.FromRecentUsage(new List<RawUsageEntry>
            {
                U("2026-11-30T08:00:00", "Active", 1, 30000, 50000),
                U("2026-11-30T10:00:00", "Active", 1, 30000, 50000),
            });
            Assert.IsNull(shortRun.StallPercent, "moins de 3 h");
            var limit = UsageAlerts.FromRecentUsage(new List<RawUsageEntry>
            {
                U("2026-11-29T08:00:00", "Active", 1, 40000, 50000),
                U("2026-11-30T08:00:00", "Active", 1, 40000, 50000),
            });
            Assert.IsNull(limit.StallPercent, "80 % : mode de préservation, pas une panne");
            Assert.AreEqual(0, limit.Disconnects);
            // Cas réel du HP (06/12/2026) : un long relevé sur secteur à 74 %, puis 100 % au moment du rapport
            var hp = UsageAlerts.FromRecentUsage(new List<RawUsageEntry>
            {
                U("2026-12-06T10:42:38", "Active", 0, 46939, 49526),
                U("2026-12-06T11:46:30", "Active", 1, 36590, 49526),
                U("2026-12-06T16:33:23", "ReportGenerated", 1, 49157, 49157),
            });
            Assert.IsNull(hp.StallPercent, "la batterie a chargé : le relevé du rapport le montre");
            Assert.AreEqual(100, hp.LastSeenPercent);
            var single = UsageAlerts.FromRecentUsage(new List<RawUsageEntry>
            {
                U("2026-12-06T08:00:00", "Active", 1, 36590, 49526),
                U("2026-12-06T16:00:00", "ReportGenerated", 1, 0, 0),
            });
            Assert.IsNull(single.StallPercent, "un seul relevé : sa durée ne prouve rien");
        }

        [TestMethod]
        public void Direct_EnChargeSansPuissance_FigeeDixMinutes_ChargeBloquee()
        {
            var clock = new Clock();
            var m = new ChargeMonitor(Fc(), 0, "", null, clock.Get);
            var src = new FakeSource { Status = { St(22500, true, charging: true) } };
            Assert.AreEqual(ChargeKind.Charging, m.Update(src).Kind);
            clock.Now = clock.Now.AddMinutes(9);
            Assert.AreEqual(ChargeKind.Charging, m.Update(src).Kind, "9 min : pas encore");
            clock.Now = clock.Now.AddMinutes(2);
            var u = m.Update(src);
            Assert.AreEqual("45 %   BRANCHÉ · CHARGE BLOQUÉE", u.DisplayText);
            Assert.AreEqual(ChargeTone.Error, u.Tone);
            StringAssert.Contains(u.Tip, "depuis 11 min");
            // La capacité bouge : la charge reprend, l'alerte disparaît
            clock.Now = clock.Now.AddMinutes(1); src.Status[0] = St(23000, true, charging: true);
            Assert.AreEqual(ChargeKind.Charging, m.Update(src).Kind);
        }

        [TestMethod]
        public void Direct_PuissanceFirmwareOuZoneDeLimite_PasDAlerte()
        {
            var clock = new Clock();
            var m = new ChargeMonitor(Fc(), 0, "", null, clock.Get);
            var src = new FakeSource { Status = { St(22500, true, charging: true, chg: 3000) } };
            m.Update(src); clock.Now = clock.Now.AddMinutes(20);
            Assert.AreEqual(ChargeKind.Charging, m.Update(src).Kind, "le firmware annonce une puissance : on le croit");

            var m80 = new ChargeMonitor(Fc(), 0, "", null, clock.Get);
            var s80 = new FakeSource { Status = { St(40000, true, charging: true) } };
            m80.Update(s80); clock.Now = clock.Now.AddMinutes(20);
            Assert.AreEqual(ChargeKind.Charging, m80.Update(s80).Kind, "80 % : zone de préservation");
        }

        [TestMethod]
        public void Historique_ChargeFigee_AnnonceeDesLOuverture_PuisLeveeSiLaChargeBouge()
        {
            var clock = new Clock();
            var m = new ChargeMonitor(Fc(17030), 0, "", null, clock.Get) { Alerts = UsageAlerts.FromRecentUsage(ZenBook()) };
            var src = new FakeSource { Status = { St(7654, true) } };   // Windows ne dit même pas « en charge »
            var u = m.Update(src);
            Assert.AreEqual("45 %   BRANCHÉ · CHARGE BLOQUÉE", u.DisplayText);
            StringAssert.Contains(u.Tip, "depuis le 24/11/2026");
            StringAssert.Contains(u.Tip, "4 fois en 7 jours");
            src.Status[0] = St(8200, true);
            Assert.AreEqual(ChargeKind.NotCharging, m.Update(src).Kind, "la capacité a bougé : l'historique ne s'applique plus");
        }

        [TestMethod]
        public void SansBatterie_VueRecemment_BatterieNonDetectee()
        {
            var clock = new Clock();
            var m = new ChargeMonitor(Fc(), 0, "", null, clock.Get) { Alerts = UsageAlerts.FromRecentUsage(ZenBook()) };
            var u = m.Update(new FakeSource());
            Assert.AreEqual("BATTERIE NON DÉTECTÉE", u.DisplayText);
            Assert.AreEqual(ChargeKind.BatteryLost, u.Kind);
            Assert.AreEqual(ChargeTone.Error, u.Tone);
            StringAssert.Contains(u.Tip, "présente le 01/12/2026 à 12:56 (45 %)");

            clock.Now = clock.Now.AddDays(8);
            Assert.AreEqual(ChargeKind.NoBattery, m.Update(new FakeSource()).Kind, "vue il y a plus de 7 jours");
            Assert.AreEqual(ChargeKind.NoBattery, new ChargeMonitor(Fc(), 0, "", null).Update(new FakeSource()).Kind, "PC fixe : aucun historique");
        }

        [TestMethod]
        public void Deconnexions_SurLaLigneDePuissanceQuandElleEstLibre()
        {
            var clock = new Clock();
            var al = new UsageAlerts { Disconnects = 3, LastDisconnect = new DateTime(2026, 12, 1, 10, 41, 0) };
            var m = new ChargeMonitor(Fc(), 0, "", null, clock.Get) { Alerts = al };
            var u = m.Update(new FakeSource { Status = { St(49000, true) } });
            Assert.AreEqual("⚠ Batterie déconnectée 3 fois en 7 jours", u.PowerText);
            StringAssert.Contains(u.PowerTip, "dernière fois le 01/12/2026 à 10:41");
            var quiet = new ChargeMonitor(Fc(), 0, "", null, clock.Get) { Alerts = new UsageAlerts { Disconnects = 1 } };
            Assert.AreEqual("", quiet.Update(new FakeSource { Status = { St(49000, true) } }).PowerText, "une seule : pas d'alerte");
        }
    }
}
