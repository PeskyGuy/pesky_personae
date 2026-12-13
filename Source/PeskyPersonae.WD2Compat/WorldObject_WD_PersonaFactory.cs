using System.Collections.Generic;
using PeskyPersonae.Core;
using PeskyPersonae.Production;
using RimWorld;
using RimWorld.Planet;
using TSA_WorldDomination;
using UnityEngine;
using Verse;

namespace PeskyPersonae.WD2Compat
{
    /// <summary>
    /// World Domination 2.0 outpost that periodically manufactures mechanical Persona colonists.
    /// Produces T1 Classifier at baseline and unlocks T2 Emulator and T3 Sub-persona via outpost upgrades.
    /// </summary>
    public class WorldObject_WD_PersonaFactory : WorldObject_WD_Outpost
    {
        private const int ProductionStepTicks = 2500;
        private const int TierGizmoGroupKey = 749182711;

        private static Texture2D cachedFactoryIcon;
        private static Texture2D cachedRedirectIcon;
        private static Texture2D cachedCancelIcon;

        private int selectedPersonaTier = 1;
        private bool factoryHalted;
        private int factoryTicksLeft = -1;

        public int MaxUnlockedTier => PersonaWD2Math.GetMaxUnlockedPersonaTier(this);

        public int EffectiveTargetTier => PersonaWD2Math.ClampFactoryTier(selectedPersonaTier, MaxUnlockedTier);

        public bool FactoryHalted => factoryHalted;

        public int FactoryTicksLeft => factoryTicksLeft;

        public override void PostAdd()
        {
            base.PostAdd();
            EnsureFactoryTimerInitialized();
        }

        private void EnsureFactoryTimerInitialized()
        {
            if (factoryTicksLeft < 0)
            {
                factoryTicksLeft = Outpost_Production_Utils.GetProductionTicksInterval(def);
            }
        }

        public int ComputeCurrentBatchCount()
        {
            float craftingSum = SumVirtualPawnSkill(SkillDefOf.Crafting);
            float mult = Outpost_Production_Utils.GetEffectiveProductionOutputMultiplier(this);
            return PersonaWD2Math.ComputeFactoryPersonaCount(EffectiveTargetTier, craftingSum, mult);
        }

        public string GetFactoryProductLine()
        {
            if (factoryHalted)
            {
                return "PP_WD2_PersonaFactoryHalted".Translate().ToString();
            }

            int tier = EffectiveTargetTier;
            int count = ComputeCurrentBatchCount();
            string tierLabel = PersonaWD2Math.GetPersonaTierDisplayName(tier);
            return "PP_WD2_PersonaFactoryProductLine".Translate(count, tierLabel).ToString();
        }

        public string GetFactoryTimeLine()
        {
            if (factoryHalted)
            {
                return "-";
            }

            if (!GetProductionPauseReason(out string _))
            {
                return "PP_WD2_PersonaFactoryPaused".Translate().ToString();
            }

            EnsureFactoryTimerInitialized();
            int interval = Mathf.Max(1, Outpost_Production_Utils.GetProductionTicksInterval(def));
            int clamped = Mathf.Clamp(factoryTicksLeft, 0, interval);
            float days = clamped / (float)PersonaWD2Math.TicksPerDay;
            return "PP_WD2_PersonaFactoryDaysLeft".Translate(days.ToString("0.0")).ToString();
        }

        protected override void Tick()
        {
            base.Tick();

            if (Faction != Faction.OfPlayer || Destroyed)
            {
                return;
            }

            EnsureFactoryTimerInitialized();
            if (factoryHalted || BlocksAutoRaidResolution())
            {
                return;
            }

            int stepTicks = PersonaWD2Math.GetFactoryConfig(def).productionStepTicks;
            if (stepTicks <= 0)
            {
                stepTicks = ProductionStepTicks;
            }

            int ticksGame = Find.TickManager?.TicksGame ?? 0;
            int offset = (ID ^ (ID >> 8)) & 0x7FF;
            if ((ticksGame + offset) % stepTicks != 0)
            {
                return;
            }

            if (!GetProductionPauseReason(out _))
            {
                return;
            }

            factoryTicksLeft -= stepTicks;
            if (factoryTicksLeft <= 0)
            {
                if (TryProducePersonaeBatch())
                {
                    factoryTicksLeft = Outpost_Production_Utils.GetProductionTicksInterval(def);
                }
                else
                {
                    factoryTicksLeft = stepTicks;
                }
            }
        }

        public bool TryProducePersonaeBatch()
        {
            int tier = EffectiveTargetTier;
            PawnKindDef kind = PersonaWD2Math.GetPersonaKindForTier(tier);
            if (kind == null)
            {
                return false;
            }

            int count = ComputeCurrentBatchCount();
            var produced = new List<Pawn>(count);
            for (int i = 0; i < count; i++)
            {
                Pawn persona = RecipeWorker_AssemblePersona.GenerateFreshPersonaPawn(kind, tier, Faction.OfPlayer);
                if (persona == null)
                {
                    continue;
                }

                OutpostPawnIdeologyUtil.ApplyPlayerPrimaryIdeoIfActive(persona);
                WorldComponent_PlayerPawnJoinTimes.Get()?.NoteJoinedPlayerFaction(persona);
                produced.Add(persona);
            }

            if (produced.Count == 0)
            {
                return false;
            }

            CompViralSpread comp = GetComponent<CompViralSpread>();
            int redirectTile = comp != null ? comp.redirectionTargetTile : -1;
            string tierLabel = PersonaWD2Math.GetPersonaTierDisplayName(tier);

            if (redirectTile >= 0)
            {
                // Try drop-pod dispatch first when enabled, researched, and in range.
                if (PlayerPawnDropPodUtility.GetTravelViaDropPod(this)
                    && RapidResponseUtility.TransportPodsResearched()
                    && PlayerPawnDropPodUtility.InDropPodRange(this, redirectTile))
                {
                    var originSlots = new List<WorldObject>();
                    PlayerPawnDropPodUtility.AddOriginSlots(originSlots, this, produced.Count);
                    PlayerPawnDropPodUtility.AllocationResult alloc = PlayerPawnDropPodUtility.Allocate(originSlots);
                    if (alloc.need > 0 && alloc.podCount == alloc.need
                        && PlayerPawnDropPodUtility.TryConsumeComponents(produced.Count * PlayerPawnDropPodUtility.ComponentCostPerLaunch, out string _))
                    {
                        WorldObject_Traveler_RapidResponseDropPod podTraveler =
                            WorldActions_Traveler.SpawnPlayerPawnDropPodTraveler(this, redirectTile, produced);
                        if (podTraveler != null)
                        {
                            Messages.Message(
                                "PP_WD2_PersonaFactoryDispatched".Translate(produced.Count, tierLabel, Label),
                                podTraveler,
                                MessageTypeDefOf.PositiveEvent);
                            InvalidateInspectCache();
                            return true;
                        }
                    }
                }

                // Fallback to caravan dispatch toward the redirected tile.
                Caravan caravan = CaravanMaker.MakeCaravan(produced, Faction.OfPlayer, Tile, addToWorldPawnsIfNotAlready: true);
                if (caravan != null)
                {
                    PlanetTile destTile = PlanetSurfaceWorldActions.PlanetTileForWdTravel(redirectTile, this);
                    caravan.pather.StartPath(destTile, null, repathImmediately: false, resetPauseStatus: false);
                    Messages.Message(
                        "PP_WD2_PersonaFactoryDispatched".Translate(produced.Count, tierLabel, Label),
                        caravan,
                        MessageTypeDefOf.PositiveEvent);
                    InvalidateInspectCache();
                    return true;
                }
            }

            // No redirect set: add assembled Personae directly to this outpost.
            int added = 0;
            for (int i = 0; i < produced.Count; i++)
            {
                if (AddPawn(produced[i]))
                {
                    added++;
                }
                else
                {
                    produced[i]?.Destroy(DestroyMode.Vanish);
                }
            }

            if (added <= 0)
            {
                return false;
            }

            Messages.Message(
                "PP_WD2_PersonaFactoryCompletedAtOutpost".Translate(added, tierLabel, Label),
                this,
                MessageTypeDefOf.PositiveEvent);
            InvalidateInspectCache();
            return true;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            if (Faction != Faction.OfPlayer)
            {
                yield break;
            }

            Texture2D icon = cachedFactoryIcon ??=
                ContentFinder<Texture2D>.Get(def?.expandingIconTexture ?? "World/WorldObjects/PP_Outpost_PersonaFactory", reportFailure: false)
                ?? TexCommand.Replant;

            yield return new Command_Action
            {
                defaultLabel = "PP_WD2_PersonaFactoryGizmo".Translate(GetFactoryProductLine()),
                defaultDesc = "PP_WD2_PersonaFactoryGizmoDesc".Translate(MaxUnlockedTier),
                icon = icon,
                groupKey = TierGizmoGroupKey,
                action = OpenTierSelectionMenu
            };

            CompViralSpread comp = GetComponent<CompViralSpread>();
            if (comp != null)
            {
                Texture2D redirectIcon = cachedRedirectIcon ??=
                    ContentFinder<Texture2D>.Get("UI/Commands/AutoSendPawn", reportFailure: false)
                    ?? TexCommand.Attack;

                yield return new Command_Action
                {
                    defaultLabel = "PP_WD2_PersonaFactorySetRedirect".Translate(),
                    defaultDesc = "PP_WD2_PersonaFactorySetRedirectDesc".Translate(),
                    icon = redirectIcon,
                    action = () => BeginRedirectTargeting(comp),
                    onHover = () => DrawRedirectHoverLine(comp)
                };

                if (comp.redirectionTargetTile >= 0)
                {
                    Texture2D cancelIcon = cachedCancelIcon ??=
                        ContentFinder<Texture2D>.Get("UI/Designators/Cancel", reportFailure: false)
                        ?? TexCommand.Replant;

                    yield return new Command_Action
                    {
                        defaultLabel = "PP_WD2_PersonaFactoryClearRedirect".Translate(),
                        defaultDesc = "PP_WD2_PersonaFactoryClearRedirectDesc".Translate(),
                        icon = cancelIcon,
                        action = () =>
                        {
                            comp.redirectionTargetTile = -1;
                            InvalidateInspectCache();
                            Messages.Message(
                                "PP_WD2_PersonaFactoryRedirectCleared".Translate(Label),
                                this,
                                MessageTypeDefOf.NeutralEvent);
                        },
                        onHover = () => DrawRedirectHoverLine(comp)
                    };
                }
            }

            if (Prefs.DevMode)
            {
                yield return new Command_Action
                {
                    defaultLabel = "DEV: Assemble Personae now",
                    action = () =>
                    {
                        if (TryProducePersonaeBatch())
                        {
                            factoryTicksLeft = Outpost_Production_Utils.GetProductionTicksInterval(def);
                        }
                    }
                };
            }
        }

        private void OpenTierSelectionMenu()
        {
            int maxTier = MaxUnlockedTier;
            float craftingSum = SumVirtualPawnSkill(SkillDefOf.Crafting);
            float mult = Outpost_Production_Utils.GetEffectiveProductionOutputMultiplier(this);
            var options = new List<FloatMenuOption>();

            for (int tier = 1; tier <= PersonaWD2Math.MaxFactoryPersonaTier; tier++)
            {
                int capturedTier = tier;
                string tierLabel = PersonaWD2Math.GetPersonaTierDisplayName(tier);
                if (tier <= maxTier)
                {
                    int batch = PersonaWD2Math.ComputeFactoryPersonaCount(tier, craftingSum, mult);
                    string entry = "PP_WD2_PersonaFactoryTierEntry".Translate(tierLabel, batch);
                    options.Add(new FloatMenuOption(entry, () =>
                    {
                        selectedPersonaTier = capturedTier;
                        factoryHalted = false;
                        InvalidateInspectCache();
                    }));
                }
                else
                {
                    string reqUpgrade = tier == 2 ? "Optio Assembly Line (T2)" : "Centurio Fabrication Line (T3)";
                    string locked = "PP_WD2_PersonaFactoryTierLocked".Translate(tierLabel, reqUpgrade);
                    options.Add(new FloatMenuOption(locked, null));
                }
            }

            options.Add(new FloatMenuOption("PP_WD2_PersonaFactoryHaltOption".Translate(), () =>
            {
                factoryHalted = true;
                InvalidateInspectCache();
            }));

            Find.WindowStack?.Add(new FloatMenu(options));
        }

        private void BeginRedirectTargeting(CompViralSpread comp)
        {
            Texture2D icon = cachedRedirectIcon ?? TexCommand.Attack;
            CameraJumper.TryJump(Tile);
            Find.WorldTargeter.BeginTargeting(
                target =>
                {
                    if (!target.Tile.Valid)
                    {
                        return false;
                    }

                    comp.redirectionTargetTile = target.Tile.tileId;
                    InvalidateInspectCache();
                    Messages.Message(
                        "PP_WD2_PersonaFactoryRedirectSet".Translate(Label, target.Tile.tileId),
                        this,
                        MessageTypeDefOf.PositiveEvent);
                    return true;
                },
                canTargetTiles: true,
                mouseAttachment: icon,
                closeWorldTabWhenFinished: false,
                onUpdate: () => WD_RadiusOverlayPrefs.NotifySuppressFillThisFrame());
        }

        private void DrawRedirectHoverLine(CompViralSpread comp)
        {
            WD_RadiusOverlayPrefs.NotifySuppressFillThisFrame();
            if (comp != null && comp.redirectionTargetTile >= 0)
            {
                GenDraw_WorldLineSmooth.DrawSmoothWorldLine(
                    Tile.tileId,
                    comp.redirectionTargetTile,
                    Find.WorldGrid,
                    WorldOverlayLineMaterials.RecruitRedirectLine,
                    1f,
                    GenDraw_WorldLineSmooth.GetPathLineLift());
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref selectedPersonaTier, "ppSelectedPersonaTier", 1);
            Scribe_Values.Look(ref factoryHalted, "ppFactoryHalted", false);
            Scribe_Values.Look(ref factoryTicksLeft, "ppFactoryTicksLeft", -1);
        }
    }
}
