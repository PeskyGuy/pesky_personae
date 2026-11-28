using System.Collections.Generic;
using HarmonyLib;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Health
{
    public class PersonaBlockedApparelExtension : DefModExtension
    {
        public List<ApparelLayerDef> blockedLayers;
        public List<BodyPartGroupDef> requiredBodyPartGroups;

        public bool BlocksApparel(ThingDef apparelDef)
        {
            ApparelProperties ap = apparelDef?.apparel;
            if (ap == null || blockedLayers == null || blockedLayers.Count == 0)
            {
                return false;
            }

            bool matchesLayer = false;
            List<ApparelLayerDef> layers = ap.layers;
            if (layers != null)
            {
                for (int i = 0; i < layers.Count; i++)
                {
                    if (blockedLayers.Contains(layers[i]))
                    {
                        matchesLayer = true;
                        break;
                    }
                }
            }

            if (!matchesLayer)
            {
                return false;
            }

            if (requiredBodyPartGroups == null || requiredBodyPartGroups.Count == 0)
            {
                return true;
            }

            List<BodyPartGroupDef> groups = ap.bodyPartGroups;
            if (groups == null || groups.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < groups.Count; i++)
            {
                if (requiredBodyPartGroups.Contains(groups[i]))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public static class PersonaAugmentUtility
    {
        private static readonly AccessTools.FieldRef<Need_MechEnergy, bool> MechEnergySelfShutdown =
            AccessTools.FieldRefAccess<Need_MechEnergy, bool>("selfShutdown");

        public static bool IsApparelBlockedByAugments(Pawn pawn, ThingDef apparelDef, out Hediff blockingHediff)
        {
            blockingHediff = null;
            if (pawn == null || apparelDef?.apparel == null)
            {
                return false;
            }

            List<Hediff> hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null || hediffs.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];
                PersonaBlockedApparelExtension ext = hediff?.def?.GetModExtension<PersonaBlockedApparelExtension>();
                if (ext != null && ext.BlocksApparel(apparelDef))
                {
                    blockingHediff = hediff;
                    return true;
                }
            }

            return false;
        }

        public static int DropBlockedApparel(Pawn pawn, Hediff installedHediff)
        {
            PersonaBlockedApparelExtension ext = installedHediff?.def?.GetModExtension<PersonaBlockedApparelExtension>();
            List<Apparel> worn = pawn?.apparel?.WornApparel;
            if (ext == null || worn == null || worn.Count == 0)
            {
                return 0;
            }

            int dropped = 0;
            for (int i = worn.Count - 1; i >= 0; i--)
            {
                Apparel ap = worn[i];
                if (ap == null || !ext.BlocksApparel(ap.def))
                {
                    continue;
                }

                if (pawn.Spawned && pawn.MapHeld != null)
                {
                    pawn.apparel.TryDrop(ap, out _, pawn.PositionHeld, forbid: false);
                }
                else
                {
                    pawn.apparel.Remove(ap);
                }

                dropped++;
            }

            if (dropped > 0 && Current.Game != null && pawn.Spawned)
            {
                Messages.Message(
                    "PP_AugmentDroppedBlockedApparel".Translate(pawn.LabelShortCap, installedHediff.Label),
                    pawn,
                    MessageTypeDefOf.NeutralEvent,
                    historical: false);
            }

            return dropped;
        }

        public static bool IsPersonaMechanitor(Pawn pawn)
        {
            if (pawn == null || !PersonaUtility.IsPersonaPawn(pawn))
            {
                return false;
            }

            if (Current.Game != null && ModsConfig.BiotechActive && MechanitorUtility.IsMechanitor(pawn))
            {
                return true;
            }

            HediffSet hediffSet = pawn.health?.hediffSet;
            if (hediffSet?.hediffs == null)
            {
                return false;
            }

            for (int i = 0; i < hediffSet.hediffs.Count; i++)
            {
                Hediff h = hediffSet.hediffs[i];
                if (h == null)
                {
                    continue;
                }

                if (h is Hediff_Mechlink
                    || (PersonaDefOf.MechlinkImplant != null && h.def == PersonaDefOf.MechlinkImplant)
                    || h.def?.defName == "MechlinkImplant")
                {
                    return true;
                }
            }

            return false;
        }

        private static string TranslateSafe(string key, NamedArgument? arg = null)
        {
            if (LanguageDatabase.activeLanguage == null)
            {
                return arg.HasValue ? $"{key}:{arg.Value.arg}" : key;
            }

            return arg.HasValue ? key.Translate(arg.Value).Resolve() : key.Translate().Resolve();
        }

        public static bool CanPayPersonaPower(Pawn pawn, float powerCost, out string reason)
        {
            if (powerCost <= 0f)
            {
                reason = null;
                return true;
            }

            Need_PersonaPower power = pawn?.needs?.TryGetNeed<Need_PersonaPower>();
            if (power == null)
            {
                reason = TranslateSafe("PP_AbilityNoPersonaPower");
                return false;
            }

            if (power.IsDormant)
            {
                reason = TranslateSafe("PP_AbilityPowerDormant");
                return false;
            }

            if (power.CurLevel + 0.0001f < powerCost)
            {
                reason = TranslateSafe("PP_AbilityNotEnoughPower", Mathf.RoundToInt(powerCost * 100f));
                return false;
            }

            reason = null;
            return true;
        }

        public static bool DrainPersonaPower(Pawn pawn, float powerCost)
        {
            if (pawn == null || powerCost <= 0f)
            {
                return false;
            }

            Need_PersonaPower power = pawn.needs?.TryGetNeed<Need_PersonaPower>();
            if (power == null)
            {
                return false;
            }

            float next = power.CurLevel - powerCost;
            power.CurLevel = next < 0f ? 0f : next;
            power.UpdatePowerHediffs(pawn.TryGetComp<CompPersonaFrame>());
            return true;
        }

        public static bool CanTransferMechEnergyTo(Pawn caster, Pawn target, out string reason)
        {
            if (caster == null || target == null || target.Dead || target.RaceProps == null || !target.RaceProps.IsMechanoid)
            {
                reason = TranslateSafe("PP_AbilityTargetMustBeFriendlyMech");
                return false;
            }

            if (target.Faction != caster.Faction)
            {
                reason = TranslateSafe("PP_AbilityTargetMustBeFriendlyMech");
                return false;
            }

            Need_MechEnergy mechEnergy = target.needs?.energy;
            if (mechEnergy == null)
            {
                reason = TranslateSafe("PP_AbilityTargetMustBeFriendlyMech");
                return false;
            }

            if (mechEnergy.CurLevelPercentage >= 0.99f)
            {
                reason = TranslateSafe("PP_AbilityTargetMechFull");
                return false;
            }

            reason = null;
            return true;
        }

        public static float ApplyMechEnergyTransfer(Pawn target, float energyFractionGain)
        {
            Need_MechEnergy mechEnergy = target?.needs?.energy;
            if (mechEnergy == null || energyFractionGain <= 0f)
            {
                return 0f;
            }

            float maxLevel = mechEnergy.MaxLevel;
            if (maxLevel <= 0f)
            {
                return 0f;
            }

            float beforePct = mechEnergy.CurLevelPercentage;
            float targetPct = Mathf.Min(1f, beforePct + energyFractionGain);
            mechEnergy.CurLevel = targetPct * maxLevel;

            if (MechEnergySelfShutdown(mechEnergy) && targetPct >= 0.15f)
            {
                MechEnergySelfShutdown(mechEnergy) = false;
                if (HediffDefOf.SelfShutdown != null && target.health?.hediffSet != null)
                {
                    Hediff shutdownHediff = target.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.SelfShutdown);
                    if (shutdownHediff != null)
                    {
                        target.health.RemoveHediff(shutdownHediff);
                    }
                }
            }

            return targetPct - beforePct;
        }

        public static int CollectFriendlyMechsInRadius(Pawn caster, float radius, List<Pawn> results)
        {
            results.Clear();
            if (caster == null || !caster.Spawned || caster.Map == null || radius <= 0f)
            {
                return 0;
            }

            float radiusSq = radius * radius;
            IReadOnlyList<Pawn> candidates = caster.Faction != null
                ? caster.Map.mapPawns.SpawnedPawnsInFaction(caster.Faction)
                : caster.Map.mapPawns.AllPawnsSpawned;
            if (candidates == null)
            {
                return 0;
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                Pawn candidate = candidates[i];
                if (candidate == null
                    || candidate == caster
                    || candidate.Dead
                    || candidate.Faction != caster.Faction
                    || candidate.RaceProps == null
                    || !candidate.RaceProps.IsMechanoid)
                {
                    continue;
                }

                if (candidate.Position.DistanceToSquared(caster.Position) <= radiusSq)
                {
                    results.Add(candidate);
                }
            }

            return results.Count;
        }

        public static bool ApplyMechOverclock(Pawn mech, HediffDef hediffDef, int durationTicks)
        {
            if (mech == null || mech.Dead || hediffDef == null || mech.health?.hediffSet == null)
            {
                return false;
            }

            Hediff hediff = mech.health.hediffSet.GetFirstHediffOfDef(hediffDef);
            if (hediff == null)
            {
                hediff = mech.health.AddHediff(hediffDef);
            }

            HediffComp_Disappears disappears = hediff?.TryGetComp<HediffComp_Disappears>();
            if (disappears != null && durationTicks > 0)
            {
                disappears.ticksToDisappear = durationTicks;
            }

            return hediff != null;
        }
    }

    public class HediffCompProperties_DropBlockedApparel : HediffCompProperties
    {
        public HediffCompProperties_DropBlockedApparel()
        {
            compClass = typeof(HediffComp_DropBlockedApparel);
        }
    }

    public class HediffComp_DropBlockedApparel : HediffComp
    {
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            PersonaAugmentUtility.DropBlockedApparel(Pawn, parent);
        }
    }

    public class PersonaBodyTypeRenderAdjustment
    {
        public BodyTypeDef bodyType;
        public Vector2 scale = Vector2.one;
        public Vector2? scaleEast;
        public Vector3 offset = Vector3.zero;
        public Vector3? offsetNorth;
        public Vector3? offsetEast;

        public Vector2 GetScaleFor(Rot4 facing)
        {
            if ((facing == Rot4.East || facing == Rot4.West) && scaleEast.HasValue)
            {
                return scaleEast.Value;
            }

            return scale;
        }

        public Vector3 GetOffsetFor(Rot4 facing, bool mirrorHorizontalX = false)
        {
            if (facing == Rot4.East)
            {
                return offsetEast ?? offset;
            }

            if (facing == Rot4.West)
            {
                Vector3 east = offsetEast ?? offset;
                return new Vector3(-east.x, east.y, east.z);
            }

            Vector3 result = facing == Rot4.North ? (offsetNorth ?? offset) : offset;
            if (mirrorHorizontalX)
            {
                result.x = -result.x;
            }

            return result;
        }
    }

    public class PawnRenderNodeProperties_PersonaBodyAttachment : PawnRenderNodeProperties
    {
        public bool scaleBaseOffsetByAdjustment;
        public ApparelLayerDef alignWithApparelLayer;
        public List<PersonaBodyTypeRenderAdjustment> bodyTypeAdjustments;

        public static float ResolveAlignedApparelLayer(
            float fallbackLayer,
            float? maxLowerOrEqualLayer,
            float? minHigherLayer)
        {
            float candidate = maxLowerOrEqualLayer.HasValue
                ? maxLowerOrEqualLayer.Value + 0.5f
                : fallbackLayer;
            if (minHigherLayer.HasValue && candidate >= minHigherLayer.Value)
            {
                candidate = minHigherLayer.Value - 0.5f;
            }

            return candidate;
        }

        public bool TryGetAdjustment(BodyTypeDef bodyType, out PersonaBodyTypeRenderAdjustment adjustment)
        {
            if (bodyType != null && bodyTypeAdjustments != null)
            {
                for (int i = 0; i < bodyTypeAdjustments.Count; i++)
                {
                    PersonaBodyTypeRenderAdjustment candidate = bodyTypeAdjustments[i];
                    if (candidate?.bodyType == null)
                    {
                        continue;
                    }

                    if (candidate.bodyType == bodyType
                        || (!string.IsNullOrEmpty(bodyType.defName) && candidate.bodyType.defName == bodyType.defName))
                    {
                        adjustment = candidate;
                        return true;
                    }
                }
            }

            adjustment = null;
            return false;
        }

        public static Vector3 ApplyBodyTypeScale(Vector3 attachmentBodyScale, PawnRenderNode node, PawnDrawParms parms)
        {
            BodyTypeDef bodyType = parms.pawn?.story?.bodyType;
            if (bodyType == null
                || !(node?.Props is PawnRenderNodeProperties_PersonaBodyAttachment bodyProps)
                || !bodyProps.TryGetAdjustment(bodyType, out PersonaBodyTypeRenderAdjustment adj))
            {
                return attachmentBodyScale;
            }

            Vector3 result = attachmentBodyScale;
            float vanillaAvg = (bodyType.bodyGraphicScale.x + bodyType.bodyGraphicScale.y) * 0.5f;
            if (vanillaAvg > 0.0001f)
            {
                result /= vanillaAvg;
            }

            Vector2 targetScale = adj.GetScaleFor(parms.facing);
            result.x *= targetScale.x;
            result.z *= targetScale.y;
            return result;
        }

        public static Vector3 ApplyBodyTypeOffset(
            Vector3 baseOffset,
            PawnRenderNode node,
            PawnDrawParms parms,
            bool mirrorHorizontalX = false)
        {
            BodyTypeDef bodyType = parms.pawn?.story?.bodyType;
            if (bodyType == null
                || !(node?.Props is PawnRenderNodeProperties_PersonaBodyAttachment bodyProps)
                || !bodyProps.TryGetAdjustment(bodyType, out PersonaBodyTypeRenderAdjustment adj))
            {
                return baseOffset;
            }

            Vector3 result = baseOffset;
            if (bodyProps.scaleBaseOffsetByAdjustment)
            {
                Vector2 targetScale = adj.GetScaleFor(parms.facing);
                result.x *= targetScale.x;
                result.z *= targetScale.y;
            }

            result += adj.GetOffsetFor(parms.facing, mirrorHorizontalX);
            return result;
        }
    }

    public class PawnRenderNodeWorker_PersonaArmorAttachment : PawnRenderNodeWorker_AttachmentBody
    {
        public override float LayerFor(PawnRenderNode node, PawnDrawParms parms)
        {
            float baseLayer = base.LayerFor(node, parms);
            if (!(node?.Props is PawnRenderNodeProperties_PersonaBodyAttachment bodyProps)
                || bodyProps.alignWithApparelLayer == null
                || node.tree == null)
            {
                return baseLayer;
            }

            float rawFallback = baseLayer - node.debugLayerOffset;
            int targetOrder = bodyProps.alignWithApparelLayer.drawOrder;
            float? maxLowerOrEqual = null;
            float? minHigher = null;

            if (PawnRenderNodeTagDefOf.ApparelBody != null
                && node.tree.TryGetNodeByTag(PawnRenderNodeTagDefOf.ApparelBody, out PawnRenderNode apparelRoot)
                && apparelRoot?.children != null)
            {
                PawnRenderNode[] children = apparelRoot.children;
                for (int i = 0; i < children.Length; i++)
                {
                    PawnRenderNode child = children[i];
                    ApparelProperties ap = child?.apparel?.def?.apparel;
                    if (ap == null || child.Worker == null)
                    {
                        continue;
                    }

                    float apLayer = child.Worker.LayerFor(child, parms) - child.debugLayerOffset;
                    if (apLayer < 15f)
                    {
                        continue;
                    }

                    ApparelLayerDef lastLayer = ap.LastLayer;
                    if (lastLayer != null && lastLayer.drawOrder > targetOrder)
                    {
                        if (!minHigher.HasValue || apLayer < minHigher.Value)
                        {
                            minHigher = apLayer;
                        }
                    }
                    else
                    {
                        if (!maxLowerOrEqual.HasValue || apLayer > maxLowerOrEqual.Value)
                        {
                            maxLowerOrEqual = apLayer;
                        }
                    }
                }
            }

            return PawnRenderNodeProperties_PersonaBodyAttachment.ResolveAlignedApparelLayer(
                rawFallback,
                maxLowerOrEqual,
                minHigher) + node.debugLayerOffset;
        }

        public override Vector3 ScaleFor(PawnRenderNode node, PawnDrawParms parms)
        {
            Vector3 baseScale = base.ScaleFor(node, parms);
            return PawnRenderNodeProperties_PersonaBodyAttachment.ApplyBodyTypeScale(baseScale, node, parms);
        }

        public override Vector3 OffsetFor(PawnRenderNode node, PawnDrawParms parms, out Vector3 pivot)
        {
            Vector3 baseOffset = base.OffsetFor(node, parms, out pivot);
            return PawnRenderNodeProperties_PersonaBodyAttachment.ApplyBodyTypeOffset(baseOffset, node, parms);
        }
    }

    public class PawnRenderNode_PersonaArmorAttachment : PawnRenderNode
    {
        public PawnRenderNode_PersonaArmorAttachment(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree)
        {
        }

        public bool UsesAccentMask => props?.shaderTypeDef?.defName == "CutoutComplex";

        public override Color ColorFor(Pawn pawn)
        {
            if (UsesAccentMask && pawn != null)
            {
                return PersonaUtility.GetPersonaAccentColor(pawn);
            }

            return Color.white;
        }

        public Shader ResolveShader()
        {
            if (UsesAccentMask)
            {
                return ShaderDatabase.CutoutComplex;
            }

            return props?.shaderTypeDef?.Shader ?? ShaderDatabase.Cutout;
        }

        public override Graphic GraphicFor(Pawn pawn)
        {
            string texPath = TexPathFor(pawn);
            if (texPath.NullOrEmpty())
            {
                return null;
            }

            Shader shader = ResolveShader();
            if (shader == null)
            {
                return null;
            }

            if (UsesAccentMask)
            {
                return GraphicDatabase.Get<Graphic_Multi>(texPath, shader, Vector2.one, ColorFor(pawn), Color.white);
            }

            return GraphicDatabase.Get<Graphic_Multi>(texPath, shader, Vector2.one, ColorFor(pawn));
        }
    }

    public class Recipe_InstallPersonaMechanitorImplant : Recipe_InstallImplant
    {
        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null)
        {
            return base.AvailableOnNow(thing, part)
                && thing is Pawn pawn
                && PersonaAugmentUtility.IsPersonaMechanitor(pawn);
        }
    }

    public class CompProperties_AbilityPersonaPowerCost : CompProperties_AbilityEffect
    {
        public float powerCost = 0.10f;

        public CompProperties_AbilityPersonaPowerCost()
        {
            compClass = typeof(CompAbilityEffect_PersonaPowerCost);
        }

        public override IEnumerable<string> ExtraStatSummary()
        {
            yield return "PP_AbilityPowerCostStat".Translate(Mathf.RoundToInt(powerCost * 100f));
        }
    }

    public class CompAbilityEffect_PersonaPowerCost : CompAbilityEffect
    {
        public new CompProperties_AbilityPersonaPowerCost Props => (CompProperties_AbilityPersonaPowerCost)props;

        public override bool CanCast => PersonaAugmentUtility.CanPayPersonaPower(parent?.pawn, Props.powerCost, out _);

        public override bool GizmoDisabled(out string reason)
        {
            return !PersonaAugmentUtility.CanPayPersonaPower(parent?.pawn, Props.powerCost, out reason);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            PersonaAugmentUtility.DrainPersonaPower(parent?.pawn, Props.powerCost);
        }

        public override bool AICanTargetNow(LocalTargetInfo target)
        {
            return PersonaAugmentUtility.CanPayPersonaPower(parent?.pawn, Props.powerCost, out _);
        }

        public override string ExtraTooltipPart()
        {
            return "PP_AbilityPowerCostStat".Translate(Mathf.RoundToInt(Props.powerCost * 100f));
        }
    }

    public class Verb_AbilityShootBeam : Verb_ShootBeam, IAbilityVerb
    {
        private Ability ability;

        private Ability ResolvedAbility => ability ?? DirectOwner as Ability;

        public Ability Ability
        {
            get => ResolvedAbility;
            set => ability = value;
        }

        public override Texture2D UIIcon => ResolvedAbility?.def?.uiIcon ?? base.UIIcon;

        public override bool Available()
        {
            if (!base.Available())
            {
                return false;
            }

            // Once activated, WarmupComplete puts the ability on cooldown before the sweep begins.
            // Keep Available() true while bursting so TryCastNextBurstShot completes all burst shots.
            if (state == VerbState.Bursting || Bursting)
            {
                return true;
            }

            Ability ab = ResolvedAbility;
            return ab == null || ab.CanCast;
        }

        public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true)
        {
            Ability ab = ResolvedAbility;
            return base.ValidateTarget(target, showMessages) && (ab == null || ab.CanApplyOn(target));
        }

        public override void OrderForceTarget(LocalTargetInfo target)
        {
            Ability ab = ResolvedAbility;
            if (ab != null)
            {
                ab.QueueCastingJob(target, LocalTargetInfo.Invalid);
                return;
            }

            base.OrderForceTarget(target);
        }

        public override void WarmupComplete()
        {
            if (caster == null || !caster.Spawned || caster.Map == null
                || (currentTarget.HasThing && currentTarget.Thing.Map != caster.Map))
            {
                Reset();
                return;
            }

            Ability ab = ResolvedAbility;
            if (ab != null)
            {
                if (!ab.CanCast)
                {
                    Reset();
                    return;
                }

                ab.Activate(currentTarget, LocalTargetInfo.Invalid);
            }

            base.WarmupComplete();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref ability, "ability");
        }
    }

    public class CompProperties_AbilityTransferMechEnergy : CompProperties_AbilityEffect
    {
        public float energyGain = 0.40f;
        public EffecterDef targetEffecterDef;

        public CompProperties_AbilityTransferMechEnergy()
        {
            compClass = typeof(CompAbilityEffect_TransferMechEnergy);
        }

        public override IEnumerable<string> ExtraStatSummary()
        {
            yield return "PP_AbilityMechEnergyRestoredStat".Translate(Mathf.RoundToInt(energyGain * 100f));
        }
    }

    public class CompAbilityEffect_TransferMechEnergy : CompAbilityEffect
    {
        public new CompProperties_AbilityTransferMechEnergy Props => (CompProperties_AbilityTransferMechEnergy)props;

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            if (!PersonaAugmentUtility.CanTransferMechEnergyTo(parent?.pawn, target.Pawn, out string reason))
            {
                if (throwMessages && !string.IsNullOrEmpty(reason) && parent?.pawn?.Map != null)
                {
                    Messages.Message(reason, target.ToTargetInfo(parent.pawn.Map), MessageTypeDefOf.RejectInput, historical: false);
                }

                return false;
            }

            return true;
        }

        public override bool CanApplyOn(LocalTargetInfo target, LocalTargetInfo dest)
        {
            return PersonaAugmentUtility.CanTransferMechEnergyTo(parent?.pawn, target.Pawn, out _);
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn targetMech = target.Pawn;
            if (targetMech == null)
            {
                return;
            }

            float restored = PersonaAugmentUtility.ApplyMechEnergyTransfer(targetMech, Props.energyGain);
            if (restored > 0f && targetMech.Spawned && targetMech.Map != null)
            {
                Props.targetEffecterDef?.SpawnAttached(targetMech, targetMech.Map)?.Cleanup();
                MoteMaker.ThrowText(
                    targetMech.DrawPos,
                    targetMech.Map,
                    "PP_MechEnergyTransferredMote".Translate(Mathf.RoundToInt(restored * 100f)),
                    Color.cyan);
            }
        }
    }

    public class CompProperties_AbilityMechOverclock : CompProperties_AbilityEffect
    {
        public float radius = 14.9f;
        public int durationTicks = 2500;
        public HediffDef hediffDef;
        public EffecterDef pulseEffecterDef;

        public CompProperties_AbilityMechOverclock()
        {
            compClass = typeof(CompAbilityEffect_MechOverclock);
        }

        public override IEnumerable<string> ExtraStatSummary()
        {
            yield return "PP_AbilityOverclockRadiusStat".Translate(radius.ToString("0.#"));
            yield return "PP_AbilityOverclockDurationStat".Translate(durationTicks.ToStringTicksToPeriod());
        }
    }

    public class CompAbilityEffect_MechOverclock : CompAbilityEffect
    {
        private static readonly List<Pawn> TmpTargets = new List<Pawn>();

        public new CompProperties_AbilityMechOverclock Props => (CompProperties_AbilityMechOverclock)props;

        public override bool GizmoDisabled(out string reason)
        {
            Pawn caster = parent?.pawn;
            if (caster != null && caster.Spawned && PersonaAugmentUtility.CollectFriendlyMechsInRadius(caster, Props.radius, TmpTargets) == 0)
            {
                reason = "PP_AbilityNoFriendlyMechsInRange".Translate();
                return true;
            }

            reason = null;
            return false;
        }

        public override bool Valid(LocalTargetInfo target, bool throwMessages = false)
        {
            Pawn caster = parent?.pawn;
            if (caster == null || PersonaAugmentUtility.CollectFriendlyMechsInRadius(caster, Props.radius, TmpTargets) == 0)
            {
                if (throwMessages && caster != null)
                {
                    Messages.Message("PP_AbilityNoFriendlyMechsInRange".Translate(), caster, MessageTypeDefOf.RejectInput, historical: false);
                }

                return false;
            }

            return true;
        }

        public override void DrawEffectPreview(LocalTargetInfo target)
        {
            Pawn caster = parent?.pawn;
            if (caster != null && caster.Spawned)
            {
                GenDraw.DrawRadiusRing(caster.Position, Props.radius);
            }
        }

        public override void Apply(LocalTargetInfo target, LocalTargetInfo dest)
        {
            base.Apply(target, dest);
            Pawn caster = parent?.pawn;
            HediffDef hediffDef = Props.hediffDef ?? PersonaDefOf.PP_Hediff_MechOverclock;
            if (caster == null || hediffDef == null)
            {
                return;
            }

            int count = PersonaAugmentUtility.CollectFriendlyMechsInRadius(caster, Props.radius, TmpTargets);
            for (int i = 0; i < count; i++)
            {
                PersonaAugmentUtility.ApplyMechOverclock(TmpTargets[i], hediffDef, Props.durationTicks);
            }

            if (caster.Spawned && caster.Map != null)
            {
                Props.pulseEffecterDef?.SpawnAttached(caster, caster.Map)?.Cleanup();
            }

            TmpTargets.Clear();
        }
    }
}
