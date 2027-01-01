using System;
using System.Collections.Generic;
using System.Management;

namespace OfbridgeLab.Battery.Engine.Sources
{
    /// <summary>
    /// Lectures WMI du moteur 2.7.000. Toute erreur = liste vide (équivalent de -ErrorAction SilentlyContinue).
    /// Aucune élévation : BatteryStaticData n'est lisible qu'en administrateur, d'où les replis du moteur.
    /// </summary>
    public sealed class WmiReader : ILiveBatterySource
    {
        public StartupSnapshot ReadStartup()
        {
            var s = new StartupSnapshot();
            var w32 = Query(@"root\cimv2", "SELECT DesignVoltage FROM Win32_Battery");
            s.Win32BatteryCount = w32.Count;
            foreach (var o in w32) { var v = ToLong(o["DesignVoltage"]); if (v.HasValue) s.Win32DesignVoltages.Add(v.Value); }

            foreach (var o in Query(@"root\wmi", "SELECT * FROM BatteryStaticData"))
            {
                s.StaticData.Add(new StaticDataRow
                {
                    DeviceName = Str(o, "DeviceName"),
                    InstanceName = Str(o, "InstanceName"),
                    DesignedCapacity = ToLong(Prop(o, "DesignedCapacity")) ?? 0,
                    DesignVoltage = ToLong(Prop(o, "DesignVoltage")) ?? 0,
                });
            }
            s.FullCharged = ReadFullCharged();
            foreach (var o in Query(@"root\cimv2", "SELECT DesignVoltage FROM Win32_PortableBattery"))
            {
                var v = ToLong(o["DesignVoltage"]); if (v.HasValue) s.PortableDesignVoltages.Add(v.Value);
            }

            try
            {
                var cs = Query(@"root\cimv2", "SELECT Manufacturer, Model FROM Win32_ComputerSystem", true);
                var bios = Query(@"root\cimv2", "SELECT SerialNumber FROM Win32_BIOS", true);
                if (cs.Count > 0 && bios.Count > 0)
                {
                    s.Identity = new SystemIdentity
                    {
                        Manufacturer = Str(cs[0], "Manufacturer"),
                        Model = Str(cs[0], "Model"),
                        BiosSerial = Str(bios[0], "SerialNumber"),
                    };
                }
            }
            catch { s.Identity = null; }
            return s;
        }

        public List<FullChargedRow> ReadFullCharged()
        {
            var l = new List<FullChargedRow>();
            foreach (var o in Query(@"root\wmi", "SELECT * FROM BatteryFullChargedCapacity"))
                l.Add(new FullChargedRow { InstanceName = Str(o, "InstanceName"), FullChargedCapacity = ToLong(Prop(o, "FullChargedCapacity")) ?? 0 });
            return l;
        }

        public List<StatusReading> ReadStatus()
        {
            var l = new List<StatusReading>();
            foreach (var o in Query(@"root\wmi", "SELECT * FROM BatteryStatus"))
            {
                var active = Prop(o, "Active");
                if (active is bool && (bool)active == false) continue;   // Where-Object { $_.Active -ne $false }
                l.Add(new StatusReading
                {
                    InstanceName = Str(o, "InstanceName"),
                    RemainingCapacity = ToLong(Prop(o, "RemainingCapacity")) ?? 0,
                    Voltage = ToLong(Prop(o, "Voltage")) ?? 0,
                    PowerOnline = ToBool(Prop(o, "PowerOnline")),
                    Charging = ToBool(Prop(o, "Charging")),
                    Discharging = ToBool(Prop(o, "Discharging")),
                    ChargeRate = ToLong(Prop(o, "ChargeRate")),
                    DischargeRate = ToLong(Prop(o, "DischargeRate")),
                });
            }
            return l;
        }

        public List<Win32BatteryReading> ReadWin32()
        {
            var l = new List<Win32BatteryReading>();
            foreach (var o in Query(@"root\cimv2", "SELECT EstimatedChargeRemaining, BatteryStatus, DesignVoltage FROM Win32_Battery"))
            {
                l.Add(new Win32BatteryReading
                {
                    EstimatedChargeRemaining = (int)(ToLong(o["EstimatedChargeRemaining"]) ?? 0),
                    BatteryStatus = (int)(ToLong(o["BatteryStatus"]) ?? 0),
                    DesignVoltage = ToLong(o["DesignVoltage"]) ?? 0,
                });
            }
            return l;
        }

        // ── Utilitaires ─────────────────────────────────────────────────────────────

        static List<ManagementBaseObject> Query(string scope, string wql, bool rethrow = false)
        {
            var l = new List<ManagementBaseObject>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(scope, wql))
                using (var results = searcher.Get())
                {
                    foreach (var o in results) l.Add(o);
                }
            }
            catch
            {
                if (rethrow) throw;
            }
            return l;
        }

        static object Prop(ManagementBaseObject o, string name)
        {
            try { return o[name]; } catch { return null; }
        }

        static string Str(ManagementBaseObject o, string name)
        {
            var v = Prop(o, name);
            return v == null ? "" : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        static long? ToLong(object v)
        {
            if (v == null) return null;
            try { return Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return null; }
        }

        static bool ToBool(object v)
        {
            if (v is bool) return (bool)v;
            return false;
        }
    }
}
