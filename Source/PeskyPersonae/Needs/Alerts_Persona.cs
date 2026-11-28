using System.Collections.Generic;
using System.Text;
using PeskyPersonae.Core;
using PeskyPersonae.Health;
using RimWorld;
using Verse;

namespace PeskyPersonae.Needs
{
    public class Alert_PersonaDormant : Alert_Critical
    {
        private readonly List<Pawn> dormantPawns = new List<Pawn>();
        private readonly StringBuilder sb = new StringBuilder();

        public Alert_PersonaDormant()
        {
            defaultLabel = "PP_AlertDormant".Translate();
        }

        public static bool ShouldAlertFor(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return false;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            bool dormant = (power != null && power.IsDormant)
                || (PersonaDefOf.PP_PowerDormancy != null && pawn.health?.hediffSet?.HasHediff(PersonaDefOf.PP_PowerDormancy) == true);
            return dormant && !PersonaChargerUtility.IsStandingOnPoweredCharger(pawn);
        }

        private List<Pawn> GetDormantPawns()
        {
            dormantPawns.Clear();
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return dormantPawns;
            }

            for (int m = 0; m < maps.Count; m++)
            {
                List<Pawn> colonists = maps[m]?.mapPawns?.FreeColonistsSpawned;
                if (colonists == null)
                {
                    continue;
                }

                for (int i = 0; i < colonists.Count; i++)
                {
                    if (ShouldAlertFor(colonists[i]))
                    {
                        dormantPawns.Add(colonists[i]);
                    }
                }
            }

            return dormantPawns;
        }

        public override TaggedString GetExplanation()
        {
            sb.Length = 0;
            for (int i = 0; i < dormantPawns.Count; i++)
            {
                sb.AppendLine("  - " + dormantPawns[i].NameShortColored.Resolve());
            }

            return "PP_AlertDormantDesc".Translate(sb.ToString().TrimEndNewlines());
        }

        public override AlertReport GetReport()
        {
            return AlertReport.CulpritsAre(GetDormantPawns());
        }
    }

    public class Alert_PersonaLowPower : Alert
    {
        private readonly List<Pawn> lowPowerPawns = new List<Pawn>();
        private readonly StringBuilder sb = new StringBuilder();

        public Alert_PersonaLowPower()
        {
            defaultLabel = "PP_AlertLowPower".Translate();
            defaultPriority = AlertPriority.Medium;
        }

        public static bool ShouldAlertFor(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Downed || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return false;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            if (power == null || !power.IsLowPower || power.IsDormant)
            {
                return false;
            }

            JobDef curDef = pawn.CurJobDef;
            if (curDef == null)
            {
                return true;
            }

            return (PersonaDefOf.PP_RechargeAtPad == null || curDef != PersonaDefOf.PP_RechargeAtPad)
                && (PersonaDefOf.PP_UsePowerCell == null || curDef != PersonaDefOf.PP_UsePowerCell);
        }

        private List<Pawn> GetLowPowerPawns()
        {
            lowPowerPawns.Clear();
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return lowPowerPawns;
            }

            for (int m = 0; m < maps.Count; m++)
            {
                List<Pawn> colonists = maps[m]?.mapPawns?.FreeColonistsSpawned;
                if (colonists == null)
                {
                    continue;
                }

                for (int i = 0; i < colonists.Count; i++)
                {
                    if (ShouldAlertFor(colonists[i]))
                    {
                        lowPowerPawns.Add(colonists[i]);
                    }
                }
            }

            return lowPowerPawns;
        }

        public override TaggedString GetExplanation()
        {
            sb.Length = 0;
            for (int i = 0; i < lowPowerPawns.Count; i++)
            {
                sb.AppendLine("  - " + lowPowerPawns[i].NameShortColored.Resolve());
            }

            return "PP_AlertLowPowerDesc".Translate(sb.ToString().TrimEndNewlines());
        }

        public override AlertReport GetReport()
        {
            return AlertReport.CulpritsAre(GetLowPowerPawns());
        }
    }

    public class Alert_PersonaNeedsRepair : Alert
    {
        private readonly List<Pawn> damagedPawns = new List<Pawn>();
        private readonly StringBuilder sb = new StringBuilder();

        public Alert_PersonaNeedsRepair()
        {
            defaultLabel = "PP_AlertNeedsRepair".Translate();
            defaultPriority = AlertPriority.Medium;
        }

        public static bool IsActivelyBeingRepaired(Pawn target, List<Pawn> colonistsOnMap)
        {
            if (target == null || PersonaDefOf.PP_RepairPersona == null)
            {
                return false;
            }

            if (target.CurJobDef == PersonaDefOf.PP_RepairPersona && target.CurJob?.targetA.Thing == target)
            {
                return true;
            }

            if (colonistsOnMap != null)
            {
                for (int i = 0; i < colonistsOnMap.Count; i++)
                {
                    Pawn worker = colonistsOnMap[i];
                    if (worker != null
                        && worker.CurJobDef == PersonaDefOf.PP_RepairPersona
                        && worker.CurJob?.targetA.Thing == target)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool ShouldAlertFor(Pawn pawn, List<Pawn> colonistsOnMap = null)
        {
            return PersonaRepairUtility.NeedsMechanicalRepair(pawn)
                && !IsActivelyBeingRepaired(pawn, colonistsOnMap);
        }

        private List<Pawn> GetDamagedPawns()
        {
            damagedPawns.Clear();
            List<Map> maps = Find.Maps;
            if (maps == null)
            {
                return damagedPawns;
            }

            for (int m = 0; m < maps.Count; m++)
            {
                List<Pawn> colonists = maps[m]?.mapPawns?.FreeColonistsSpawned;
                if (colonists == null)
                {
                    continue;
                }

                for (int i = 0; i < colonists.Count; i++)
                {
                    if (ShouldAlertFor(colonists[i], colonists))
                    {
                        damagedPawns.Add(colonists[i]);
                    }
                }
            }

            return damagedPawns;
        }

        public override AlertPriority Priority
        {
            get
            {
                for (int i = 0; i < damagedPawns.Count; i++)
                {
                    if (PersonaRepairUtility.NeedsUrgentMechanicalRepair(damagedPawns[i]))
                    {
                        return AlertPriority.High;
                    }
                }

                return AlertPriority.Medium;
            }
        }

        public override TaggedString GetExplanation()
        {
            sb.Length = 0;
            for (int i = 0; i < damagedPawns.Count; i++)
            {
                sb.AppendLine("  - " + damagedPawns[i].NameShortColored.Resolve());
            }

            return "PP_AlertNeedsRepairDesc".Translate(sb.ToString().TrimEndNewlines());
        }

        public override AlertReport GetReport()
        {
            return AlertReport.CulpritsAre(GetDamagedPawns());
        }
    }
}
