using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace PeskyPersonae.Archivium
{
    public class CompProperties_PeriodicElectricArcs : CompProperties
    {
        public IntRange intervalTicks = new IntRange(180, 460);
        public IntRange arcsPerBurst = new IntRange(2, 4);
        public float arcRadius = 4.4f;
        public float minArcRadius = 1.6f;
        public float glowScale = 2.2f;
        public bool requirePower = true;
        public FleckDef arcFleckA;
        public FleckDef arcFleckB;
        public FleckDef sparkFleck;
        public SoundDef dischargeSound;

        public CompProperties_PeriodicElectricArcs()
        {
            compClass = typeof(CompPeriodicElectricArcs);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string err in base.ConfigErrors(parentDef))
            {
                yield return err;
            }

            if (intervalTicks.min <= 0 || intervalTicks.max < intervalTicks.min)
            {
                yield return $"{parentDef?.defName}: CompProperties_PeriodicElectricArcs intervalTicks must be positive.";
            }

            if (arcRadius <= 0f)
            {
                yield return $"{parentDef?.defName}: CompProperties_PeriodicElectricArcs arcRadius must be > 0.";
            }
        }
    }

    public class CompPeriodicElectricArcs : ThingComp
    {
        private CompPowerTrader powerComp;
        private int nextBurstTick;

        public CompProperties_PeriodicElectricArcs Props => (CompProperties_PeriodicElectricArcs)props;

        public static Vector3 ComputeArcOffset(float angleRad, float radiusFraction, float minRadius, float maxRadius)
        {
            float clampedFrac = Mathf.Clamp01(radiusFraction);
            float r = Mathf.Lerp(Mathf.Max(0f, minRadius), Mathf.Max(minRadius, maxRadius), clampedFrac);
            return new Vector3(Mathf.Cos(angleRad) * r, 0f, Mathf.Sin(angleRad) * r);
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            powerComp = parent.GetComp<CompPowerTrader>();
            ScheduleNextBurst();
        }

        public override void CompTick()
        {
            base.CompTick();

            int now = Find.TickManager?.TicksGame ?? 0;
            if (now < nextBurstTick)
            {
                return;
            }

            ScheduleNextBurst();

            if (!parent.Spawned || parent.Map == null)
            {
                return;
            }

            if (Props.requirePower && powerComp != null && !powerComp.PowerOn)
            {
                return;
            }

            EmitElectricBurst(parent.Map);
        }

        private void ScheduleNextBurst()
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            nextBurstTick = now + Props.intervalTicks.RandomInRange;
        }

        private void EmitElectricBurst(Map map)
        {
            Vector3 center = parent.DrawPos;
            int count = Mathf.Max(1, Props.arcsPerBurst.RandomInRange);

            for (int i = 0; i < count; i++)
            {
                float angle = Rand.Range(0f, Mathf.PI * 2f);
                Vector3 offset = ComputeArcOffset(angle, Rand.Value, Props.minArcRadius, Props.arcRadius);
                Vector3 pos = center + offset;

                FleckDef arcDef = (i % 2 == 0)
                    ? (Props.arcFleckA ?? Props.arcFleckB)
                    : (Props.arcFleckB ?? Props.arcFleckA);
                if (arcDef != null)
                {
                    FleckMaker.Static(pos, map, arcDef, Rand.Range(0.75f, 1.45f));
                }

                if (Props.sparkFleck != null)
                {
                    FleckMaker.Static(pos, map, Props.sparkFleck, Rand.Range(1.0f, 1.8f));
                }

                FleckMaker.ThrowMicroSparks(pos, map);
            }

            if (Props.glowScale > 0f)
            {
                FleckMaker.ThrowLightningGlow(center, map, Props.glowScale);
            }

            if (Props.dischargeSound != null)
            {
                Props.dischargeSound.PlayOneShot(new TargetInfo(parent.Position, map));
            }
        }
    }
}
