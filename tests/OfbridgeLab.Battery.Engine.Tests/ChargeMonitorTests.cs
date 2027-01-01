using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OfbridgeLab.Battery.Engine.Tests
{
    [TestClass]
    public class ChargeMonitorTests
    {
        const long Unknown = -2147483648;   // valeur « inconnue » renvoyée par Windows (mesurée sur le HP)

        static List<FullChargedRow> Fc(long full = 50000) { return new List<FullChargedRow> { new FullChargedRow { InstanceName = "BAT0", FullChargedCapacity = full } }; }

        static StatusReading St(long remaining, bool ac, bool charging = false, bool discharging = false, long? chg = Unknown, long? dis = Unknown, long volt = 12500)
        {
            return new StatusReading { InstanceName = "BAT0", RemainingCapacity = remaining, PowerOnline = ac, Charging = charging, Discharging = discharging, ChargeRate = chg, DischargeRate = dis, Voltage = volt };
        }

        sealed class Clock { public DateTime Now = new DateTime(2026, 12, 1, 10, 0, 0); public DateTime Get() { return Now; } }

        [TestMethod]
        public void EnCharge_PuissanceFirmware_TempsRestant()
        {
            var m = new ChargeMonitor(Fc(), 0, "", null);
            var src = new FakeSource { Status = { St(25000, true, charging: true, chg: 25000, dis: Unknown) } };
            var u = m.Update(src);
            Assert.AreEqual("50 %   EN CHARGE", u.DisplayText);
            Assert.AreEqual(ChargeKind.Charging, u.Kind);
            Assert.AreEqual(50, u.Percent);
            Assert.AreEqual("▲ 25,0 W  ·  pleine dans ≈ 1 h 00", u.PowerText);
            Assert.AreEqual("firmware", u.PowerSource);
            Assert.AreEqual(12500, u.NewVoltageMv);
            Assert.AreEqual(0, src.Win32Reads, "Win32_Battery ne doit être lu qu'en repli");
            Assert.IsNull(m.Update(src).NewVoltageMv, "tension inchangée : pas de reconstruction de la fiche");
        }

        [TestMethod]
        public void FinDeCharge_ChargingVraiAZeroWatt_ChargeeEtUnSeulBip()
        {
            var m = new ChargeMonitor(Fc(), 0, "", null);
            var src = new FakeSource { Status = { St(49500, true, charging: true, chg: 0) } };   // 99 %, Charging = vrai, 0 W
            var u1 = m.Update(src);
            Assert.AreEqual("99 %   CHARGÉE · SECTEUR", u1.DisplayText);
            Assert.AreEqual(ChargeKind.Full, u1.Kind);
            Assert.IsTrue(u1.Beep);
            Assert.IsFalse(m.Update(src).Beep, "le bip ne se rejoue pas toutes les 5 s");
        }

        [TestMethod]
        public void SonCoupe_PasDeBip_EtPasDeBipTardifALaReactivation()
        {
            var m = new ChargeMonitor(Fc(), 0, "", null) { SoundOn = false };
            var src = new FakeSource { Status = { St(50000, true) } };
            Assert.IsFalse(m.Update(src).Beep);
            m.SoundOn = true;
            Assert.IsFalse(m.Update(src).Beep);
        }

        [TestMethod]
        public void BrancheVersQuatreVingts_LimiteDeChargeProbable()
        {
            var m = new ChargeMonitor(Fc(), 0, "", null);
            var u = m.Update(new FakeSource { Status = { St(40000, true) } });
            Assert.AreEqual("80 %   BRANCHÉ · LIMITE DE CHARGE ?", u.DisplayText);
            Assert.AreEqual(ChargeTone.Warning, u.Tone);
            StringAssert.StartsWith(u.Tip, "LIMITE DE CHARGE PROBABLE");
        }

        [TestMethod]
        public void BrancheHorsZone_NeChargePas()
        {
            var m = new ChargeMonitor(Fc(), 0, "", null);
            var u = m.Update(new FakeSource { Status = { St(35000, true) } });
            Assert.AreEqual("70 %   BRANCHÉ · NE CHARGE PAS", u.DisplayText);
            Assert.AreEqual(ChargeTone.Error, u.Tone);
        }

        [TestMethod]
        public void SecteurEtDecharge_TroisLecturesDeSuite_SeDechargeSurSecteur()
        {
            var m = new ChargeMonitor(Fc(), 0, "", null);
            var src = new FakeSource { Status = { St(35000, true, discharging: true, dis: 8000) } };
            Assert.AreEqual(ChargeKind.NotCharging, m.Update(src).Kind);
            Assert.AreEqual(ChargeKind.NotCharging, m.Update(src).Kind);
            var u = m.Update(src);
            Assert.AreEqual("70 %   SE DÉCHARGE SUR SECTEUR", u.DisplayText);
            Assert.AreEqual(ChargeKind.AcDischarge, u.Kind);
            StringAssert.Contains(u.Tip, "câble USB-C");
            Assert.AreEqual("▼ 8,0 W", u.PowerText, "sur secteur : pas d'autonomie affichée");
        }

        [TestMethod]
        public void SurBatterie_SansPuissanceFirmware_ConsommationHabituellePuisMesure()
        {
            var clock = new Clock();
            var m = new ChargeMonitor(Fc(), 10000, "20 000 mWh sur 2,0 h de batterie", null, clock.Get);
            var src = new FakeSource { Status = { St(30000, false) } };
            var u = m.Update(src);
            Assert.AreEqual("60 %   SUR BATTERIE", u.DisplayText);
            Assert.AreEqual("▼ ≈ 10,0 W habituels  ·  autonomie ≈ 3 h 00", u.PowerText);
            Assert.AreEqual("habituel", u.PowerSource);
            StringAssert.Contains(u.PowerTip, "20 000 mWh sur 2,0 h de batterie");

            // Mesure entre le 1er et le dernier CHANGEMENT de palier : 2 500 mWh perdus en 3 min → 50 W
            clock.Now = clock.Now.AddMinutes(1); src.Status[0] = St(29500, false);
            Assert.AreEqual("habituel", m.Update(src).PowerSource, "un seul changement : pas encore de mesure");
            clock.Now = clock.Now.AddMinutes(3); src.Status[0] = St(27000, false);
            var u2 = m.Update(src);
            Assert.AreEqual("mesure", u2.PowerSource);
            Assert.AreEqual("▼ ≈ 50,0 W  ·  autonomie ≈ 0 h 32", u2.PowerText);
        }

        [TestMethod]
        public void CapacitePleineNonAppariee_RepliWin32Battery()
        {
            var m = new ChargeMonitor(new List<FullChargedRow>(), 0, "", null);
            var src = new FakeSource
            {
                Status = { St(30000, false) },
                Win32 = { new Win32BatteryReading { EstimatedChargeRemaining = 64, BatteryStatus = 1, DesignVoltage = 12100 } },
            };
            var u = m.Update(src);
            Assert.AreEqual(1, src.Win32Reads);
            Assert.AreEqual("64 %   SUR BATTERIE", u.DisplayText);
        }

        [TestMethod]
        public void SansBatteryStatus_CodesWin32()
        {
            var m = new ChargeMonitor(Fc(), 0, "", null);
            var src = new FakeSource { Win32 = { new Win32BatteryReading { EstimatedChargeRemaining = 40, BatteryStatus = 6 }, new Win32BatteryReading { EstimatedChargeRemaining = 61, BatteryStatus = 2 } } };
            var u = m.Update(src);
            Assert.AreEqual("50 %   EN CHARGE  ·  2 batt.", u.DisplayText);   // moyenne 50,5 → arrondi au pair
        }

        [TestMethod]
        public void AucuneBatterie()
        {
            var u = new ChargeMonitor(Fc(), 0, "", null).Update(new FakeSource());
            Assert.AreEqual("AUCUNE BATTERIE DÉTECTÉE", u.DisplayText);
            Assert.AreEqual(ChargeKind.NoBattery, u.Kind);
            Assert.IsNull(u.Percent);
            Assert.AreEqual("", u.PowerText);
        }

        [TestMethod]
        public void PuissanceInconnue_Rejetee()
        {
            Assert.IsNull(ChargeMonitor.ValidRate(Unknown));
            Assert.IsNull(ChargeMonitor.ValidRate(2147483647));
            Assert.IsNull(ChargeMonitor.ValidRate(null));
            Assert.AreEqual(0L, ChargeMonitor.ValidRate(0));
        }
    }
}
