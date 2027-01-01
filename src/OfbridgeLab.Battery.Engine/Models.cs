using System;
using System.Collections.Generic;

namespace OfbridgeLab.Battery.Engine
{
    /// <summary>Une batterie après lecture, replis WMI et garde-fou firmware.</summary>
    public sealed class BatteryInfo
    {
        public string Name, Mfg, Chemistry;
        public long DesignCap, FullCap;
        /// <summary>Nombre de cycles du firmware, ou « n.c. » (0 = non communiqué, jamais « 0 cycle »).</summary>
        public string Cycles;
        /// <summary>null = non calculable (≠ 0 %, qui signifierait une batterie morte).</summary>
        public double? Health;
        /// <summary>Capacité de référence retenue pour l'usure (0 = aucune).</summary>
        public long RefCap;
        public bool Estimated;
        public DateTime? RefDate;
        public string RawId = "", RawMfg = "", RawSerial = "";
    }

    // ── Données Windows lues une fois au démarrage (WMI) ──────────────────────────
    public sealed class StaticDataRow
    {
        public string DeviceName, InstanceName;
        public long DesignedCapacity, DesignVoltage;
    }

    public sealed class FullChargedRow
    {
        public string InstanceName;
        public long FullChargedCapacity;
    }

    public sealed class SystemIdentity
    {
        public string Manufacturer, Model, BiosSerial;
    }

    public sealed class StartupSnapshot
    {
        /// <summary>Nombre d'instances Win32_Battery (0 = aucune batterie vue par Windows).</summary>
        public int Win32BatteryCount;
        /// <summary>Win32_Battery.DesignVoltage (malgré son nom : tension ACTUELLE).</summary>
        public List<long> Win32DesignVoltages = new List<long>();
        public List<StaticDataRow> StaticData = new List<StaticDataRow>();
        public List<FullChargedRow> FullCharged = new List<FullChargedRow>();
        /// <summary>Win32_PortableBattery.DesignVoltage : vraie tension nominale, lisible sans droits admin.</summary>
        public List<long> PortableDesignVoltages = new List<long>();
        /// <summary>null si Win32_ComputerSystem / Win32_BIOS illisibles.</summary>
        public SystemIdentity Identity;
    }

    /// <summary>Référence lue dans le fichier partagé ofbridge.battery-history/1.</summary>
    public sealed class SharedReference
    {
        public long MWh;
        public DateTime? Date;
    }

    // ── Résultats ─────────────────────────────────────────────────────────────────
    public enum Severity { Neutral, Info, Success, Warning, Error }

    public sealed class Verdict
    {
        /// <summary>Texte du moteur : « BONNE », « USÉE », « À REMPLACER », « À CONFIRMER ».</summary>
        public string Text;
        public Severity Severity;
        /// <summary>Explication détaillée (1re ligne = titre).</summary>
        public string Tip;
    }

    /// <summary>Ligne libellé / valeur (propriétés : liées par l'interface WPF).</summary>
    public sealed class InfoRow
    {
        public string Label { get; set; }
        public string Value { get; set; }
        public string Note { get; set; }
    }

    public enum SegmentKind { AC, Battery, Suspended, Unknown }

    public sealed class TimelineSegment
    {
        public SegmentKind Kind;
        /// <summary>Début et largeur en fraction de la journée (0–1).</summary>
        public double StartFraction, WidthFraction;
        public string Tip;
    }

    public sealed class TimelineDay
    {
        public DateTime Date;
        public List<TimelineSegment> Segments = new List<TimelineSegment>();
    }

    public sealed class WearPoint
    {
        public DateTime Date;
        public long Capacity;
        public double Percent;
        public bool Changed;
        public bool Drop;
        /// <summary>Relevé partiel : batterie présente une partie de la journée seulement (capacités moyennées). Écarté des calculs.</summary>
        public bool Partial;
    }

    public sealed class WearDrop
    {
        public WearPoint From, To;
    }
}
