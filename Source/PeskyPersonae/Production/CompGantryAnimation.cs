using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Production
{
    public class CompProperties_GantryAnimation : CompProperties
    {
        public AnimationDef animationDef;
        public GraphicData shaftGraphicData;

        public Vector3 northMinOffset = new Vector3(-1.11328125f, 0f, 0f);
        public Vector3 northMaxOffset = new Vector3(-0.015625f, 0f, 0f);

        public Vector3 southMinOffset = new Vector3(-0.34375f, 0f, 0f);
        public Vector3 southMaxOffset = new Vector3(0.75390625f, 0f, 0f);

        public Vector3 eastMinOffset = new Vector3(0f, 0f, -0.265625f);
        public Vector3 eastMaxOffset = new Vector3(0f, 0f, 0.71875f);

        public Vector3 westMinOffset = new Vector3(0f, 0f, -0.265625f);
        public Vector3 westMaxOffset = new Vector3(0f, 0f, 0.71875f);

        public float altitudeOffset = 0.03658537f;
        public float initialNormalizedPos = 0.5f;

        public CompProperties_GantryAnimation()
        {
            compClass = typeof(CompGantryAnimation);
        }

        public Vector3 EvaluateOffset(Rot4 rotation, float normalizedPos)
        {
            float t = Mathf.Clamp01(normalizedPos);
            if (rotation == Rot4.North)
            {
                return Vector3.Lerp(northMinOffset, northMaxOffset, t);
            }
            if (rotation == Rot4.East)
            {
                return Vector3.Lerp(eastMinOffset, eastMaxOffset, t);
            }
            if (rotation == Rot4.West)
            {
                return Vector3.Lerp(westMinOffset, westMaxOffset, t);
            }
            return Vector3.Lerp(southMinOffset, southMaxOffset, t);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string err in base.ConfigErrors(parentDef))
            {
                yield return err;
            }

            if (shaftGraphicData == null || string.IsNullOrEmpty(shaftGraphicData.texPath))
            {
                yield return $"{parentDef?.defName ?? "Unknown"} CompProperties_GantryAnimation requires shaftGraphicData with a valid texPath.";
            }

            if (animationDef == null)
            {
                yield return $"{parentDef?.defName ?? "Unknown"} CompProperties_GantryAnimation requires an animationDef.";
            }
        }
    }

    public class Building_ChassisGantry : Building_WorkTable
    {
        private CompGantryAnimation gantryComp;

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            gantryComp = GetComp<CompGantryAnimation>();
        }

        public override void UsedThisTick()
        {
            base.UsedThisTick();
            gantryComp?.Notify_UsedThisTick();
        }
    }

    public class CompGantryAnimation : ThingComp
    {
        private static readonly AnimationWorker_Keyframes KeyframeWorker = new AnimationWorker_Keyframes();

        private int activeTicks;
        private bool randomStartApplied;
        private int lastNotifiedTick = -999;

        private CompPowerTrader powerComp;
        private CompFlickable flickableComp;
        private CompBreakdownable breakdownableComp;

        public CompProperties_GantryAnimation Props => (CompProperties_GantryAnimation)props;

        public int ActiveTicks => activeTicks;

        public float NormalizedPos => EvaluateNormalizedPos(Props?.animationDef, activeTicks, Props?.initialNormalizedPos ?? 0.5f);

        public static float EvaluateNormalizedPos(AnimationDef animDef, int tick, float fallbackPos = 0.5f)
        {
            if (animDef == null || animDef.keyframeParts == null || animDef.keyframeParts.Count == 0)
            {
                return Mathf.Clamp01(fallbackPos);
            }

            KeyframeAnimationPart part = null;
            foreach (KeyValuePair<PawnRenderNodeTagDef, KeyframeAnimationPart> entry in animDef.keyframeParts)
            {
                if (entry.Value == null)
                {
                    continue;
                }

                if (entry.Key != null && entry.Key.defName == "Root")
                {
                    part = entry.Value;
                    break;
                }

                if (part == null)
                {
                    part = entry.Value;
                }
            }

            if (part == null || part.keyframes == null || part.keyframes.Count == 0)
            {
                return Mathf.Clamp01(fallbackPos);
            }

            int duration = animDef.durationTicks > 0 ? animDef.durationTicks : part.keyframes[part.keyframes.Count - 1].tick;
            int wrappedTick = duration > 0 ? ((tick % duration) + duration) % duration : 0;
            Vector3 offset = KeyframeWorker.OffsetAtTick(wrappedTick, animDef, null, part, default);
            return Mathf.Clamp01(offset.x);
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            powerComp = parent.GetComp<CompPowerTrader>();
            flickableComp = parent.GetComp<CompFlickable>();
            breakdownableComp = parent.GetComp<CompBreakdownable>();
            if (!respawningAfterLoad && !randomStartApplied)
            {
                AnimationDef animDef = Props?.animationDef;
                if (animDef != null && animDef.startOnRandomTick && animDef.durationTicks > 0 && parent != null)
                {
                    activeTicks = (int)((uint)(parent.thingIDNumber * 2654435761u) % (uint)animDef.durationTicks);
                }
                randomStartApplied = true;
            }
        }

        public void Notify_UsedThisTick()
        {
            int ticksGame = Current.Game != null && Find.TickManager != null
                ? Find.TickManager.TicksGame
                : 0;
            Notify_UsedThisTick(ticksGame);
        }

        public void Notify_UsedThisTick(int currentTick)
        {
            if (!CanOperate())
            {
                return;
            }

            if (lastNotifiedTick != currentTick)
            {
                lastNotifiedTick = currentTick;
                activeTicks++;
            }
        }

        public bool CanOperate()
        {
            if (powerComp != null && !powerComp.PowerOn)
            {
                return false;
            }

            if (flickableComp != null && !flickableComp.SwitchIsOn)
            {
                return false;
            }

            if (breakdownableComp != null && breakdownableComp.BrokenDown)
            {
                return false;
            }

            return true;
        }

        public bool IsActivelyWorking()
        {
            if (!CanOperate())
            {
                return false;
            }

            int ticksGame = Current.Game != null && Find.TickManager != null
                ? Find.TickManager.TicksGame
                : -1;
            return ticksGame >= 0 && lastNotifiedTick >= ticksGame - 1;
        }

        public Vector3 GetCurrentDrawPos()
        {
            Vector3 basePos = parent != null ? parent.DrawPos : Vector3.zero;
            Rot4 rot = parent != null ? parent.Rotation : Rot4.South;
            Vector3 offset = Props != null ? Props.EvaluateOffset(rot, NormalizedPos) : Vector3.zero;
            Vector3 drawPos = basePos + offset;
            drawPos.y += Props?.altitudeOffset ?? 0.03658537f;
            return drawPos;
        }

        public override void PostDraw()
        {
            base.PostDraw();
            if (parent == null || !parent.Spawned || Props?.shaftGraphicData == null)
            {
                return;
            }

            Graphic shaftGraphic = Props.shaftGraphicData.Graphic;
            if (shaftGraphic == null)
            {
                return;
            }

            Rot4 rot = parent.Rotation;
            Vector3 drawPos = GetCurrentDrawPos();
            shaftGraphic.Draw(drawPos, rot, parent);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref activeTicks, "gantryActiveTicks", 0);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (activeTicks < 0)
                {
                    activeTicks = 0;
                }
                randomStartApplied = true;
            }
        }
    }
}
