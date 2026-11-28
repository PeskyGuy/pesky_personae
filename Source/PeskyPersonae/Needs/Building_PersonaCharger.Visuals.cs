using System.Collections.Generic;
using PeskyPersonae.Production;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace PeskyPersonae.Needs
{
    [StaticConstructorOnStartup]
    public partial class Building_PersonaCharger
    {
        private const int TicksToExtendWire = 70;
        private const float MinWireExtension = 0.32f;

        private static Material progressBarFilledMat;
        private static Material progressBarUnfilledMat;
        private static Material chargerWireMat;
        private static bool triedLoadWireMat;

        private readonly Dictionary<Pawn, Mote> chargingMotes = new Dictionary<Pawn, Mote>();
        private readonly List<Pawn> staleMoteBuffer = new List<Pawn>();
        private Mote moteCablePulse;
        private Sustainer chargingSustainer;
        private int wireExtensionTicks;

        private bool UsesDockWire => def != null && def.passability != Traversability.Standable && def.hasInteractionCell;

        public static float ComputeBarFillPercent(
            bool wasteEnabled,
            float wastePerFullCharge,
            int storedWasteCount,
            int wasteStackLimit,
            float partialWaste,
            float fallbackChargePercent)
        {
            if (wasteEnabled && wastePerFullCharge > 0f)
            {
                if (wasteStackLimit > 0)
                {
                    float total = (storedWasteCount < 0 ? 0 : storedWasteCount) + (partialWaste < 0f ? 0f : partialWaste);
                    return Mathf.Clamp01(total / wasteStackLimit);
                }

                return Mathf.Clamp01(partialWaste);
            }

            return Mathf.Clamp01(fallbackChargePercent);
        }

        public float GetBarFillPercent()
        {
            bool wasteEnabled = PersonaWasteUtility.ShouldGenerateWastepacks();
            float wastePerFull = ChargerExt.wastePerFullCharge;
            int stored = containerComp?.TotalStackCount ?? 0;
            int limit = containerComp?.Props?.stackLimit ?? 0;

            float fallbackCharge = 0f;
            if (!wasteEnabled || wastePerFull <= 0f)
            {
                fallbackCharge = GetAverageActiveChargePercent();
            }

            return ComputeBarFillPercent(wasteEnabled, wastePerFull, stored, limit, accumulatedWaste, fallbackCharge);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            DrawProgressBar(drawLoc);
            DrawDockChargingWire(drawLoc);
        }

        private void DrawProgressBar(Vector3 drawLoc)
        {
            FillableBarRequestWithRotation? barData = def?.building?.barDrawData;
            if (!barData.HasValue)
            {
                return;
            }

            if (progressBarFilledMat == null)
            {
                progressBarFilledMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.9f, 0.85f, 0.2f));
            }
            if (progressBarUnfilledMat == null)
            {
                progressBarUnfilledMat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.22f, 0.22f, 0.23f, 1f));
            }

            GenDraw.FillableBarRequest bar = def.building.BarDrawDataFor(Rotation);
            float heightOffset = def.altitudeLayer == AltitudeLayer.FloorEmplacement ? 0.05f : 0.1f;
            bar.center = drawLoc + Vector3.up * heightOffset;
            bar.fillPercent = GetBarFillPercent();
            bar.filledMat = progressBarFilledMat;
            bar.unfilledMat = progressBarUnfilledMat;
            bar.rotation = Rotation;
            GenDraw.DrawFillableBar(bar);
        }

        private void DrawDockChargingWire(Vector3 drawLoc)
        {
            if (!UsesDockWire || wireExtensionTicks <= 0 || !Spawned)
            {
                return;
            }

            Material wire = GetChargerWireMaterial();
            if (wire == null)
            {
                return;
            }

            float t = Mathf.Clamp01((float)wireExtensionTicks / TicksToExtendWire);
            float eased = EaseInOutQuart(t);
            Pawn docked = GetFirstDockedChargingPawn();
            Vector3 start = drawLoc;
            Vector3 target = docked != null && docked.Spawned
                ? docked.DrawPos
                : InteractionCell.ToVector3Shifted();
            Vector3 end = Vector3.Lerp(start, target, Mathf.Max(eased, MinWireExtension));
            start.y = AltitudeLayer.BuildingOnTop.AltitudeFor();
            end.y = AltitudeLayer.BuildingOnTop.AltitudeFor();
            GenDraw.DrawLineBetween(start, end, wire, 1f);
        }

        private void TickChargingEffects()
        {
            bool chargingNow = IsPowered && HasAnyChargingPawn;
            if (!chargingNow && chargingMotes.Count == 0 && chargingSustainer == null && wireExtensionTicks == 0)
            {
                return;
            }

            if (chargingNow)
            {
                if (UsesDockWire && wireExtensionTicks < TicksToExtendWire)
                {
                    wireExtensionTicks++;
                }

                MaintainChargingMotes();
                MaintainDockCablePulse();
                MaintainChargingSound();
            }
            else
            {
                if (wireExtensionTicks > 0)
                {
                    wireExtensionTicks--;
                }

                chargingMotes.Clear();
                moteCablePulse = null;
                EndChargingSound();
            }
        }

        private void MaintainChargingMotes()
        {
            ThingDef chargeMoteDef = ThingDefOf.Mote_MechCharging;
            if (chargeMoteDef == null || Map == null)
            {
                return;
            }

            foreach (KeyValuePair<Pawn, IntVec3> kv in activeUsers)
            {
                MaintainPawnChargeMote(kv.Key, chargeMoteDef);
            }

            foreach (Pawn dormant in dormantChargingPawns)
            {
                MaintainPawnChargeMote(dormant, chargeMoteDef);
            }

            if (chargingMotes.Count > 0)
            {
                staleMoteBuffer.Clear();
                foreach (KeyValuePair<Pawn, Mote> kv in chargingMotes)
                {
                    Pawn p = kv.Key;
                    if (p == null || p.Dead || !p.Spawned || p.Map != Map
                        || (!activeUsers.ContainsKey(p) && !dormantChargingPawns.Contains(p)))
                    {
                        staleMoteBuffer.Add(p);
                    }
                }

                for (int i = 0; i < staleMoteBuffer.Count; i++)
                {
                    chargingMotes.Remove(staleMoteBuffer[i]);
                }
            }
        }

        private void MaintainPawnChargeMote(Pawn pawn, ThingDef chargeMoteDef)
        {
            if (pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map != Map)
            {
                return;
            }

            if (!chargingMotes.TryGetValue(pawn, out Mote mote) || mote == null || mote.Destroyed)
            {
                mote = MoteMaker.MakeAttachedOverlay(pawn, chargeMoteDef, Vector3.zero, 1f, -1f);
                chargingMotes[pawn] = mote;
            }

            mote?.Maintain();
        }

        private void MaintainDockCablePulse()
        {
            if (!UsesDockWire || Map == null || wireExtensionTicks < TicksToExtendWire)
            {
                return;
            }

            ThingDef pulseDef = ThingDefOf.Mote_ChargingCablesPulse;
            if (pulseDef == null)
            {
                return;
            }

            if (moteCablePulse == null || moteCablePulse.Destroyed)
            {
                moteCablePulse = MoteMaker.MakeInteractionOverlay(pulseDef, this, new TargetInfo(InteractionCell, Map));
            }

            moteCablePulse?.Maintain();
        }

        private void MaintainChargingSound()
        {
            SoundDef sound = SoundDefOf.MechChargerCharging;
            if (sound == null || !Spawned)
            {
                return;
            }

            if (chargingSustainer == null || chargingSustainer.Ended)
            {
                chargingSustainer = sound.TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
            }

            chargingSustainer?.Maintain();
        }

        private void PlayChargingStartSound()
        {
            if (Spawned && IsPowered && SoundDefOf.MechChargerStart != null)
            {
                SoundDefOf.MechChargerStart.PlayOneShot(this);
            }
        }

        private void EndChargingSound()
        {
            if (chargingSustainer != null)
            {
                chargingSustainer.End();
                chargingSustainer = null;
            }
        }

        private void StopAllChargingEffects()
        {
            EndChargingSound();
            chargingMotes.Clear();
            moteCablePulse = null;
            wireExtensionTicks = 0;
        }

        private float GetAverageActiveChargePercent()
        {
            float sum = 0f;
            int count = 0;
            foreach (KeyValuePair<Pawn, IntVec3> kv in activeUsers)
            {
                Need_PersonaPower need = kv.Key?.needs?.TryGetNeed<Need_PersonaPower>();
                if (need != null)
                {
                    sum += need.CurLevelPercentage;
                    count++;
                }
            }

            foreach (Pawn dormant in dormantChargingPawns)
            {
                Need_PersonaPower need = dormant?.needs?.TryGetNeed<Need_PersonaPower>();
                if (need != null)
                {
                    sum += need.CurLevelPercentage;
                    count++;
                }
            }

            return count > 0 ? sum / count : 0f;
        }

        private Pawn GetFirstDockedChargingPawn()
        {
            foreach (KeyValuePair<Pawn, IntVec3> kv in activeUsers)
            {
                if (kv.Key != null && kv.Key.Spawned && !kv.Key.Dead)
                {
                    return kv.Key;
                }
            }

            foreach (Pawn dormant in dormantChargingPawns)
            {
                if (dormant != null && dormant.Spawned && !dormant.Dead)
                {
                    return dormant;
                }
            }

            return null;
        }

        public const string ChargerWireTexPath = "Other/BundledWires";

        private static Material GetChargerWireMaterial()
        {
            if (!triedLoadWireMat)
            {
                triedLoadWireMat = true;
                if (ContentFinder<Texture2D>.Get(ChargerWireTexPath, reportFailure: false) != null)
                {
                    chargerWireMat = MaterialPool.MatFrom(ChargerWireTexPath, ShaderDatabase.Transparent, Color.white);
                }
            }

            return chargerWireMat;
        }

        private static float EaseInOutQuart(float val)
        {
            if (val < 0.5f)
            {
                return 8f * val * val * val * val;
            }

            float inv = -2f * val + 2f;
            return 1f - (inv * inv * inv * inv) / 2f;
        }
    }
}
