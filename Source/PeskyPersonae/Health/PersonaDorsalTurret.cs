using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Needs;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace PeskyPersonae.Health
{
    public class HediffCompProperties_PersonaTurret : HediffCompProperties
    {
        public ThingDef turretDef;
        public float angleOffset;
        public bool autoAttack = true;
        public float powerDrainPerBurst = 0.002f;
        public int activeScanIntervalTicks = HediffComp_PersonaTurret.ActiveScanIntervalTicks;
        public int peacetimeScanIntervalTicks = HediffComp_PersonaTurret.PeacetimeFallbackScanIntervalTicks;

        public HediffCompProperties_PersonaTurret()
        {
            compClass = typeof(HediffComp_PersonaTurret);
        }

        public override IEnumerable<string> ConfigErrors(HediffDef parentDef)
        {
            foreach (string err in base.ConfigErrors(parentDef))
            {
                yield return err;
            }

            if (turretDef == null)
            {
                yield return "HediffCompProperties_PersonaTurret requires turretDef.";
            }
        }
    }

    public class HediffComp_PersonaTurret : HediffComp, IAttackTargetSearcher
    {
        private Thing gun;
        private int burstCooldownTicksLeft;
        private int burstWarmupTicksLeft;
        private LocalTargetInfo currentTarget = LocalTargetInfo.Invalid;
        private LocalTargetInfo lastAttackedTarget = LocalTargetInfo.Invalid;
        private int lastAttackTargetTick;

        public bool fireAtWill = true;
        public float curRotation;

        public HediffCompProperties_PersonaTurret Props => (HediffCompProperties_PersonaTurret)props;

        public CompEquippable GunCompEq => gun?.TryGetComp<CompEquippable>();

        public Verb AttackVerb => GunCompEq?.PrimaryVerb;

        public bool WarmingUp => burstWarmupTicksLeft > 0;

        public float CurrentRotation => currentTarget.IsValid ? curRotation : 0f;

        public LocalTargetInfo CurrentTarget => currentTarget;

        Thing IAttackTargetSearcher.Thing => Pawn;

        Verb IAttackTargetSearcher.CurrentEffectiveVerb => AttackVerb;

        LocalTargetInfo IAttackTargetSearcher.LastAttackedTarget => lastAttackedTarget;

        int IAttackTargetSearcher.LastAttackTargetTick => lastAttackTargetTick;

        public bool CanShoot => CanShootNow(Pawn, fireAtWill, AttackVerb);

        public static bool CanShootNow(Pawn pawn, bool fireAtWillEnabled, Verb attackVerb)
        {
            if (pawn == null || attackVerb == null)
            {
                return false;
            }

            if (!pawn.Spawned || pawn.Dead || pawn.Downed || !pawn.Awake())
            {
                return false;
            }

            if (pawn.stances?.stunner != null && pawn.stances.stunner.Stunned)
            {
                return false;
            }

            if (PersonaDefOf.PP_PowerDormancy != null
                && pawn.health?.hediffSet != null
                && pawn.health.hediffSet.HasHediff(PersonaDefOf.PP_PowerDormancy))
            {
                return false;
            }

            if (pawn.WorkTagIsDisabled(WorkTags.Violent))
            {
                return false;
            }

            if (pawn.IsColonistPlayerControlled && !fireAtWillEnabled)
            {
                return false;
            }

            return true;
        }

        public static float ComputeBarrelAngle(Vector3 pawnPos, Vector3 targetPos, float angleOffset = 0f)
        {
            Vector3 delta = targetPos - pawnPos;
            if (delta.sqrMagnitude < 0.0001f)
            {
                return angleOffset;
            }

            return delta.AngleFlat() + angleOffset;
        }

        public override string CompTipStringExtra => fireAtWill
            ? "PP_DorsalTurretTipActive".Translate().Resolve()
            : "PP_DorsalTurretTipHold".Translate().Resolve();

        public override void CompPostMake()
        {
            base.CompPostMake();
            EnsureGun();
        }

        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            EnsureGun();
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            ResetCurrentTarget();
            if (gun != null && !gun.Destroyed)
            {
                gun.Destroy();
            }

            gun = null;
        }

        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Deep.Look(ref gun, "dorsalTurretGun");
            Scribe_Values.Look(ref burstCooldownTicksLeft, "burstCooldownTicksLeft", 0);
            Scribe_Values.Look(ref burstWarmupTicksLeft, "burstWarmupTicksLeft", 0);
            Scribe_TargetInfo.Look(ref currentTarget, "currentTarget", LocalTargetInfo.Invalid);
            Scribe_Values.Look(ref fireAtWill, "fireAtWill", defaultValue: true);
            Scribe_TargetInfo.Look(ref lastAttackedTarget, "lastAttackedTarget", LocalTargetInfo.Invalid);
            Scribe_Values.Look(ref lastAttackTargetTick, "lastAttackTargetTick", 0);
            Scribe_Values.Look(ref curRotation, "curRotation", 0f);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                EnsureGun();
                UpdateGunVerbs();
            }
        }

        public void EnsureGun()
        {
            if (gun == null && Props?.turretDef != null)
            {
                gun = ThingMaker.MakeThing(Props.turretDef);
                UpdateGunVerbs();
            }
        }

        public void UpdateGunVerbs()
        {
            List<Verb> verbs = GunCompEq?.AllVerbs;
            if (verbs == null)
            {
                return;
            }

            for (int i = 0; i < verbs.Count; i++)
            {
                Verb verb = verbs[i];
                verb.caster = Pawn;
                verb.castCompleteCallback = OnBurstCompleted;
            }
        }

        private void OnBurstCompleted()
        {
            Verb verb = AttackVerb;
            if (verb?.verbProps != null)
            {
                burstCooldownTicksLeft = verb.verbProps.defaultCooldownTime.SecondsToTicks();
            }

            float drain = Props?.powerDrainPerBurst ?? 0f;
            if (drain > 0f && Pawn != null)
            {
                Need_PersonaPower power = Pawn.needs?.TryGetNeed<Need_PersonaPower>();
                if (power != null)
                {
                    float next = power.CurLevel - drain;
                    power.CurLevel = next < 0f ? 0f : next;
                }
            }
        }

        public void ResetCurrentTarget()
        {
            currentTarget = LocalTargetInfo.Invalid;
            burstWarmupTicksLeft = 0;
        }

        private bool IsTargetValid(LocalTargetInfo target)
        {
            if (!target.IsValid || !target.HasThing)
            {
                return false;
            }

            Thing thing = target.Thing;
            if (thing.Destroyed || !thing.Spawned || thing.Map != Pawn.Map)
            {
                return false;
            }

            if (thing is Pawn targetPawn && (targetPawn.Dead || targetPawn.Downed))
            {
                return false;
            }

            return AttackVerb != null && AttackVerb.CanHitTarget(target);
        }

        public const int ActiveScanIntervalTicks = 10;
        public const int PeacetimeFallbackScanIntervalTicks = 120;
        private const int MapThreatCacheDurationTicks = 60;

        private static int cachedThreatMapId = -1;
        private static int cachedThreatCheckTick = -99999;
        private static bool cachedMapHasActiveThreat;

        public static bool ShouldScanForAutoTarget(bool hasActiveThreatOnMap, bool isDrafted, bool onActiveInterval, bool onPeacetimeFallbackInterval)
        {
            if (!onActiveInterval)
            {
                return false;
            }

            if (isDrafted || hasActiveThreatOnMap)
            {
                return true;
            }

            return onPeacetimeFallbackInterval;
        }

        private static bool MapHasActiveThreatCached(Map map)
        {
            if (map == null)
            {
                return false;
            }

            int ticksGame = Find.TickManager?.TicksGame ?? 0;
            if (map.uniqueID == cachedThreatMapId
                && ticksGame >= cachedThreatCheckTick
                && ticksGame - cachedThreatCheckTick < MapThreatCacheDurationTicks)
            {
                return cachedMapHasActiveThreat;
            }

            cachedThreatMapId = map.uniqueID;
            cachedThreatCheckTick = ticksGame;
            cachedMapHasActiveThreat = GenHostility.AnyHostileActiveThreatToPlayer(map, countDormantPawnsAsHostile: false, canBeFogged: false);
            return cachedMapHasActiveThreat;
        }

        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            if (!currentTarget.IsValid
                && !WarmingUp
                && burstCooldownTicksLeft <= 0
                && gun != null
                && AttackVerb?.state != VerbState.Bursting)
            {
                int activeTicks = Props.activeScanIntervalTicks > 0 ? Props.activeScanIntervalTicks : ActiveScanIntervalTicks;
                int peaceTicks = Props.peacetimeScanIntervalTicks > 0 ? Props.peacetimeScanIntervalTicks : PeacetimeFallbackScanIntervalTicks;
                if (!Props.autoAttack || Pawn == null || !Pawn.IsHashIntervalTick(activeTicks))
                {
                    return;
                }

                if (Pawn.Faction == Faction.OfPlayer)
                {
                    bool hasThreat = MapHasActiveThreatCached(Pawn.Map);
                    if (!ShouldScanForAutoTarget(hasThreat, Pawn.Drafted, onActiveInterval: true, Pawn.IsHashIntervalTick(peaceTicks)))
                    {
                        return;
                    }
                }
            }

            EnsureGun();
            if (!CanShoot)
            {
                if (currentTarget.IsValid)
                {
                    ResetCurrentTarget();
                }

                return;
            }

            Verb verb = AttackVerb;
            if (verb.caster != Pawn)
            {
                UpdateGunVerbs();
            }

            if (currentTarget.IsValid)
            {
                if (!IsTargetValid(currentTarget))
                {
                    ResetCurrentTarget();
                }
                else
                {
                    curRotation = ComputeBarrelAngle(Pawn.DrawPos, currentTarget.CenterVector3, Props.angleOffset);
                }
            }

            verb.VerbTick();
            if (verb.state == VerbState.Bursting)
            {
                return;
            }

            if (WarmingUp)
            {
                burstWarmupTicksLeft--;
                if (burstWarmupTicksLeft == 0 && currentTarget.IsValid)
                {
                    verb.TryStartCastOn(
                        currentTarget,
                        surpriseAttack: false,
                        canHitNonTargetPawns: true,
                        preventFriendlyFire: true,
                        nonInterruptingSelfCast: true);
                    lastAttackTargetTick = Find.TickManager.TicksGame;
                    lastAttackedTarget = currentTarget;
                }

                return;
            }

            if (burstCooldownTicksLeft > 0)
            {
                burstCooldownTicksLeft--;
                return;
            }

            if (Props.autoAttack && Pawn.IsHashIntervalTick(ActiveScanIntervalTicks))
            {
                if (Pawn.Faction == Faction.OfPlayer)
                {
                    bool hasThreat = MapHasActiveThreatCached(Pawn.Map);
                    if (!ShouldScanForAutoTarget(hasThreat, Pawn.Drafted, onActiveInterval: true, Pawn.IsHashIntervalTick(PeacetimeFallbackScanIntervalTicks)))
                    {
                        return;
                    }
                }

                IAttackTarget found = AttackTargetFinder.BestShootTargetFromCurrentPosition(
                    this,
                    TargetScanFlags.NeedThreat | TargetScanFlags.NeedAutoTargetable | TargetScanFlags.NeedLOSToAll);
                currentTarget = found != null ? new LocalTargetInfo(found.Thing) : LocalTargetInfo.Invalid;
                if (currentTarget.IsValid)
                {
                    curRotation = ComputeBarrelAngle(Pawn.DrawPos, currentTarget.CenterVector3, Props.angleOffset);
                    burstWarmupTicksLeft = 1;
                }
                else
                {
                    ResetCurrentTarget();
                }
            }
        }

        private const int DorsalTurretFireAtWillGroupKey = 749182315;

        public override IEnumerable<Gizmo> CompGetGizmos()
        {
            if (Pawn == null || !Pawn.IsColonistPlayerControlled)
            {
                yield break;
            }

            yield return new Command_Toggle
            {
                defaultLabel = "PP_DorsalTurretFireAtWill".Translate(),
                defaultDesc = "PP_DorsalTurretFireAtWillDesc".Translate(),
                icon = TexCommand.FireAtWill,
                groupKey = DorsalTurretFireAtWillGroupKey,
                isActive = () => fireAtWill,
                toggleAction = () =>
                {
                    fireAtWill = !fireAtWill;
                    if (!fireAtWill)
                    {
                        ResetCurrentTarget();
                    }
                }
            };
        }
    }

    public static class PersonaDorsalRenderUtility
    {
        public const string DorsalMountTag = "PersonaDorsalMount";
        public const string DorsalMountPartDefName = "PP_DorsalMount";
        public const float FarSideHorizontalOffsetX = 0.06f;
        public const float FarSideHorizontalOffsetZ = 0.03f;
        public const float FarSideMountLayer = -2f;
        public const float FarSideBarrelLayer = -1f;

        public static BodyPartRecord ResolveMountPart(PawnRenderNode node)
        {
            return node?.bodyPart ?? node?.hediff?.Part;
        }

        public static bool IsDualDorsalMount(BodyPartRecord part)
        {
            return part?.def != null
                && (part.def == PersonaDefOf.PP_DorsalMount
                    || part.def.defName == DorsalMountPartDefName);
        }

        public static bool IsMirroredDorsalMount(BodyPartRecord part)
        {
            return part != null && part.flipGraphic;
        }

        public static bool IsMirroredDorsalMount(PawnRenderNode node)
        {
            return IsMirroredDorsalMount(ResolveMountPart(node));
        }

        public static bool ShouldFlipDorsalGraphic(BodyPartRecord part, Rot4 facing)
        {
            if (!IsMirroredDorsalMount(part))
            {
                return false;
            }

            return facing == Rot4.North || facing == Rot4.South;
        }

        public static bool IsFarSideHorizontalMount(BodyPartRecord part, Rot4 facing)
        {
            if (!IsDualDorsalMount(part))
            {
                return false;
            }

            bool isLeft = IsMirroredDorsalMount(part);
            if (facing == Rot4.East)
            {
                return isLeft;
            }

            if (facing == Rot4.West)
            {
                return !isLeft;
            }

            return false;
        }

        public static float AdjustLayerForDorsalMount(float baseLayer, BodyPartRecord part, Rot4 facing, bool isBarrel)
        {
            if (IsFarSideHorizontalMount(part, facing))
            {
                return isBarrel ? FarSideBarrelLayer : FarSideMountLayer;
            }

            return baseLayer;
        }

        public static Vector3 GetSideParallaxOffset(BodyPartRecord part, Rot4 facing, Pawn pawn, bool scaleByBodySize)
        {
            if (!IsFarSideHorizontalMount(part, facing))
            {
                return Vector3.zero;
            }

            float x = facing == Rot4.East ? FarSideHorizontalOffsetX : -FarSideHorizontalOffsetX;
            float z = FarSideHorizontalOffsetZ;
            if (scaleByBodySize && pawn?.story?.bodyType != null)
            {
                Vector2 bodyScale = pawn.story.bodyType.bodyGraphicScale;
                x *= bodyScale.x;
                z *= bodyScale.y;
            }

            return new Vector3(x, 0f, z);
        }

        public static Vector3 AdjustOffsetForDorsalMount(
            Vector3 baseOffset,
            BodyPartRecord part,
            Rot4 facing,
            Pawn pawn,
            bool scaleByBodySize,
            bool mirrorHorizontalX)
        {
            Vector3 result = baseOffset;
            if (mirrorHorizontalX && ShouldFlipDorsalGraphic(part, facing))
            {
                result.x = -result.x;
            }

            result += GetSideParallaxOffset(part, facing, pawn, scaleByBodySize);
            return result;
        }

        public static int MigrateLegacyDorsalImplants(Pawn pawn)
        {
            HediffSet hediffSet = pawn?.health?.hediffSet;
            List<Hediff> hediffs = hediffSet?.hediffs;
            List<BodyPartRecord> allParts = pawn?.RaceProps?.body?.AllParts;
            if (hediffs == null || hediffs.Count == 0 || allParts == null || allParts.Count == 0)
            {
                return 0;
            }

            BodyPartRecord rightMount = null;
            BodyPartRecord leftMount = null;
            for (int i = 0; i < allParts.Count; i++)
            {
                BodyPartRecord candidate = allParts[i];
                if (!IsDualDorsalMount(candidate))
                {
                    continue;
                }

                if (candidate.flipGraphic)
                {
                    leftMount ??= candidate;
                }
                else
                {
                    rightMount ??= candidate;
                }
            }

            if (rightMount == null && leftMount == null)
            {
                return 0;
            }

            int migrated = 0;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                if (h?.def?.tags == null
                    || !h.def.tags.Contains(DorsalMountTag)
                    || h.Part == null
                    || IsDualDorsalMount(h.Part))
                {
                    continue;
                }

                if (h.Part.def == null || h.Part.def.defName != "Torso")
                {
                    continue;
                }

                BodyPartRecord target = null;
                if (rightMount != null && !HasDorsalImplantOnPart(hediffs, rightMount))
                {
                    target = rightMount;
                }
                else if (leftMount != null && !HasDorsalImplantOnPart(hediffs, leftMount))
                {
                    target = leftMount;
                }

                if (target == null)
                {
                    continue;
                }

                h.Part = target;
                migrated++;
            }

            if (migrated > 0 && Current.Game != null)
            {
                hediffSet.DirtyCache();
                pawn.Drawer?.renderer?.renderTree?.SetDirty();
            }

            return migrated;
        }

        private static bool HasDorsalImplantOnPart(List<Hediff> hediffs, BodyPartRecord part)
        {
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                if (h != null
                    && h.Part == part
                    && h.def?.tags != null
                    && h.def.tags.Contains(DorsalMountTag))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public class PawnRenderNode_PersonaDorsalMount : PawnRenderNode
    {
        public PawnRenderNode_PersonaDorsalMount(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree)
        {
        }

        public override bool FlipGraphic(PawnDrawParms parms)
        {
            BodyPartRecord part = PersonaDorsalRenderUtility.ResolveMountPart(this);
            bool flip = PersonaDorsalRenderUtility.ShouldFlipDorsalGraphic(part, parms.facing);
            if (props != null)
            {
                if (props.flipGraphic)
                {
                    flip = !flip;
                }

                if (props.drawData != null && props.drawData.FlipForRot(parms.facing))
                {
                    flip = !flip;
                }
            }

            if (debugFlip)
            {
                flip = !flip;
            }

            return flip;
        }
    }

    public class PawnRenderNodeWorker_PersonaDorsalMount : PawnRenderNodeWorker_AttachmentBody
    {
        public override Vector3 ScaleFor(PawnRenderNode node, PawnDrawParms parms)
        {
            Vector3 baseScale = base.ScaleFor(node, parms);
            return PawnRenderNodeProperties_PersonaBodyAttachment.ApplyBodyTypeScale(baseScale, node, parms);
        }

        public override float LayerFor(PawnRenderNode node, PawnDrawParms parms)
        {
            float baseLayer = base.LayerFor(node, parms);
            return PersonaDorsalRenderUtility.AdjustLayerForDorsalMount(
                baseLayer,
                PersonaDorsalRenderUtility.ResolveMountPart(node),
                parms.facing,
                isBarrel: false);
        }

        public override Vector3 OffsetFor(PawnRenderNode node, PawnDrawParms parms, out Vector3 pivot)
        {
            Vector3 baseOffset = base.OffsetFor(node, parms, out pivot);
            BodyPartRecord part = PersonaDorsalRenderUtility.ResolveMountPart(node);
            bool flipDorsal = PersonaDorsalRenderUtility.ShouldFlipDorsalGraphic(part, parms.facing);
            Vector3 bodyAdjusted = PawnRenderNodeProperties_PersonaBodyAttachment.ApplyBodyTypeOffset(
                baseOffset,
                node,
                parms,
                mirrorHorizontalX: flipDorsal);
            bool scaleByBodySize = (node?.Props?.drawData?.scaleOffsetByBodySize ?? false)
                || node?.Props is PawnRenderNodeProperties_PersonaBodyAttachment;
            return PersonaDorsalRenderUtility.AdjustOffsetForDorsalMount(
                bodyAdjusted,
                part,
                parms.facing,
                parms.pawn,
                scaleByBodySize,
                mirrorHorizontalX: false);
        }
    }

    public class PawnRenderNode_PersonaTurretBarrel : PawnRenderNode
    {
        public PawnRenderNode_PersonaTurretBarrel(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree)
        {
        }

        public override Graphic GraphicFor(Pawn pawn)
        {
            string texPath = TexPathFor(pawn);
            if (texPath.NullOrEmpty())
            {
                return null;
            }

            return GraphicDatabase.Get<Graphic_Single>(texPath, ShaderDatabase.Cutout, Vector2.one, ColorFor(pawn));
        }

        public override bool FlipGraphic(PawnDrawParms parms)
        {
            return false;
        }

        public override Mesh GetMesh(PawnDrawParms parms)
        {
            return meshSet?.MeshAt(Rot4.North);
        }
    }

    public class PawnRenderNodeWorker_PersonaTurretBarrel : PawnRenderNodeWorker_AttachmentBody
    {
        public override Vector3 ScaleFor(PawnRenderNode node, PawnDrawParms parms)
        {
            Vector3 baseScale = base.ScaleFor(node, parms);
            return PawnRenderNodeProperties_PersonaBodyAttachment.ApplyBodyTypeScale(baseScale, node, parms);
        }

        public override float LayerFor(PawnRenderNode node, PawnDrawParms parms)
        {
            float baseLayer = base.LayerFor(node, parms);
            return PersonaDorsalRenderUtility.AdjustLayerForDorsalMount(
                baseLayer,
                PersonaDorsalRenderUtility.ResolveMountPart(node),
                parms.facing,
                isBarrel: true);
        }

        public override Vector3 OffsetFor(PawnRenderNode node, PawnDrawParms parms, out Vector3 pivot)
        {
            Vector3 baseOffset = base.OffsetFor(node, parms, out pivot);
            BodyPartRecord part = PersonaDorsalRenderUtility.ResolveMountPart(node);
            bool flipDorsal = PersonaDorsalRenderUtility.ShouldFlipDorsalGraphic(part, parms.facing);
            if (flipDorsal)
            {
                baseOffset.x = -baseOffset.x;
            }

            Vector3 bodyAdjusted = PawnRenderNodeProperties_PersonaBodyAttachment.ApplyBodyTypeOffset(
                baseOffset,
                node,
                parms,
                mirrorHorizontalX: flipDorsal);
            bool scaleByBodySize = (node?.Props?.drawData?.scaleOffsetByBodySize ?? false)
                || node?.Props is PawnRenderNodeProperties_PersonaBodyAttachment;
            return PersonaDorsalRenderUtility.AdjustOffsetForDorsalMount(
                bodyAdjusted,
                part,
                parms.facing,
                parms.pawn,
                scaleByBodySize,
                mirrorHorizontalX: false);
        }

        public override Quaternion RotationFor(PawnRenderNode node, PawnDrawParms parms)
        {
            Quaternion rot = base.RotationFor(node, parms);
            if (!parms.Portrait && node?.hediff is HediffWithComps hwc)
            {
                HediffComp_PersonaTurret comp = hwc.TryGetComp<HediffComp_PersonaTurret>();
                if (comp != null)
                {
                    rot *= Quaternion.AngleAxis(comp.CurrentRotation, Vector3.up);
                }
            }

            return rot;
        }
    }

    public class Recipe_RemovePersonaImplant : Recipe_RemoveImplant
    {
        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer, List<Thing> ingredients, Bill bill)
        {
            if (pawn?.health?.hediffSet == null)
            {
                return;
            }

            bool isViolation = !MedicalRecipesUtility.IsClean(pawn, part) && IsViolationOnPawn(pawn, part, Faction.OfPlayer);
            if (billDoer != null)
            {
                if (CheckSurgeryFail(billDoer, pawn, ingredients, part, bill))
                {
                    return;
                }

                TaleRecorder.RecordTale(TaleDefOf.DidSurgery, billDoer, pawn);
                if (part != null && !IsPartNotMissing(pawn, part))
                {
                    return;
                }

                Hediff target = FindMatchingImplant(pawn, recipe?.removesHediff, part);
                if (target != null)
                {
                    if (target.def.spawnThingOnRemoved != null && pawn.Spawned && pawn.Map != null)
                    {
                        GenSpawn.Spawn(target.def.spawnThingOnRemoved, pawn.Position, pawn.Map);
                    }

                    pawn.health.RemoveHediff(target);
                }
            }

            if (isViolation)
            {
                ReportViolation(pawn, billDoer, pawn.HomeFaction, -70);
            }
        }

        public static Hediff FindMatchingImplant(Pawn pawn, HediffDef removesHediff, BodyPartRecord part)
        {
            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null || removesHediff == null)
            {
                return null;
            }

            if (part != null)
            {
                for (int i = 0; i < hediffs.Count; i++)
                {
                    Hediff h = hediffs[i];
                    if (h != null && h.def == removesHediff && h.Part == part)
                    {
                        return h;
                    }
                }
            }

            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                if (h != null && h.def == removesHediff)
                {
                    return h;
                }
            }

            return null;
        }

        private static bool IsPartNotMissing(Pawn pawn, BodyPartRecord part)
        {
            foreach (BodyPartRecord candidate in pawn.health.hediffSet.GetNotMissingParts())
            {
                if (candidate == part)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
