using System.Collections.Generic;
using System.Text;

namespace OfbridgeLab.Battery.Engine.Tests
{
    /// <summary>Rapports synthétiques reprenant la forme des rapports powercfg (namespace, attributs, éléments).</summary>
    static class Fixtures
    {
        public const string Ns = "http://schemas.microsoft.com/battery/2012";

        public static string Batt(string id, string mfg, string design, string full, string cycles, string serial = "SN1", string chem = "LiP")
        {
            return "<Battery><Id>" + id + "</Id><Manufacturer>" + mfg + "</Manufacturer><SerialNumber>" + serial +
                   "</SerialNumber><Chemistry>" + chem + "</Chemistry><DesignCapacity>" + design + "</DesignCapacity>" +
                   "<FullChargeCapacity>" + full + "</FullChargeCapacity><CycleCount>" + cycles + "</CycleCount></Battery>";
        }

        public static string Entry(string date, long design, long full, long active = 0, long cs = 0, int changed = 0)
        {
            return "<HistoryEntry StartDate=\"" + date + "T00:00:00Z\" LocalStartDate=\"" + date + "T00:00:00\" DesignCapacity=\"" + design +
                   "\" FullChargeCapacity=\"" + full + "\" ActiveDcEnergy=\"" + active + "\" CsDcEnergy=\"" + cs + "\" BatteryChanged=\"" + changed + "\" />";
        }

        public static string Usage(int ac, string type, long duration100ns, long discharge)
        {
            return "<UsageEntry Ac=\"" + ac + "\" EntryType=\"" + type + "\" Duration=\"" + duration100ns + "\" Discharge=\"" + discharge + "\" />";
        }

        public static string Xml(IEnumerable<string> batteries, IEnumerable<string> history = null, IEnumerable<string> usage = null)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?><BatteryReport xmlns=\"").Append(Ns).Append("\"><Batteries>");
            foreach (var b in batteries) sb.Append(b);
            sb.Append("</Batteries><History>");
            if (history != null) foreach (var h in history) sb.Append(h);
            sb.Append("</History><RecentUsage>");
            if (usage != null) foreach (var u in usage) sb.Append(u);
            sb.Append("</RecentUsage></BatteryReport>");
            return sb.ToString();
        }

        public const string HtmlHeader = "<table><tr><td>SYSTEM PRODUCT NAME</td><td>HP HP Spectre x360 Convertible 13-w0XX</td></tr></table>";

        public static string Row(string date, string time, string state, string source, string cap)
        {
            return "<tr class=\"even\"><td class=\"dateTime\"><span class=\"date\">" + date + "</span> <span class=\"time\">" + time +
                   "</span></td><td class=\"state\">" + state + "</td><td class=\"acdc\">" + source + "</td><td class=\"percent\">" + cap + "</td></tr>";
        }

        public static StartupSnapshot Wmi(int count = 1)
        {
            return new StartupSnapshot { Win32BatteryCount = count, Win32DesignVoltages = { 12340 } };
        }
    }

    sealed class FakeSource : ILiveBatterySource
    {
        public List<StatusReading> Status = new List<StatusReading>();
        public List<Win32BatteryReading> Win32 = new List<Win32BatteryReading>();
        public int Win32Reads;
        public List<StatusReading> ReadStatus() { return Status; }
        public List<Win32BatteryReading> ReadWin32() { Win32Reads++; return Win32; }
    }
}
