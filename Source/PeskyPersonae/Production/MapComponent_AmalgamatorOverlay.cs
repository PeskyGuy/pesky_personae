using System.Collections.Generic;
using PeskyPersonae.Core;
using RimWorld;
using UnityEngine;
using Verse;

namespace PeskyPersonae.Production
{
    /// <summary>
    /// Draws a map-wide DeepDrill-style CellBoolDrawer overlay highlighting already-exhausted
    /// Mechanoid Substrate terrain whenever an Amalgamator is selected, minified, or being placed/relocated.
    /// </summary>
    public class MapComponent_AmalgamatorOverlay : MapComponent, ICellBoolGiver
    {
        private static readonly Color ExhaustedOverlayColor = new Color(0.92f, 0.28f, 0.16f);
        private const float OverlayOpacity = 0.42f;

        private CellBoolDrawer drawer;
        private bool markedThisFrame;
        private bool wasActiveLastFrame;

        public MapComponent_AmalgamatorOverlay(Map map) : base(map)
        {
        }

        private static CompProperties_Amalgamator ResolveAmalgamatorProps()
        {
            ThingDef amalgamatorDef = PersonaDefOf.PP_Amalgamator ?? DefDatabase<ThingDef>.GetNamedSilentFail("PP_Amalgamator");
            return amalgamatorDef?.GetCompProperties<CompProperties_Amalgamator>();
        }

        public Color Color => ResolveAmalgamatorProps()?.exhaustedOverlayColor ?? ExhaustedOverlayColor;

        private CellBoolDrawer Drawer
        {
            get
            {
                if (drawer == null && map != null)
                {
                    float opacity = ResolveAmalgamatorProps()?.exhaustedOverlayOpacity ?? OverlayOpacity;
                    drawer = new CellBoolDrawer(this, map.Size.x, map.Size.z, opacity);
                }

                return drawer;
            }
        }

        public static bool IsAmalgamatorDef(BuildableDef def)
        {
            return def is ThingDef td && td.GetCompProperties<CompProperties_Amalgamator>() != null;
        }

        public static bool IsAmalgamatorThing(Thing thing)
        {
            if (thing == null)
            {
                return false;
            }

            if (thing is MinifiedThing minified)
            {
                return IsAmalgamatorDef(minified.InnerThing?.def);
            }

            if (thing is Blueprint blueprint)
            {
                return IsAmalgamatorDef(blueprint.def?.entityDefToBuild);
            }

            if (thing is Frame frame)
            {
                return IsAmalgamatorDef(frame.def?.entityDefToBuild);
            }

            return IsAmalgamatorDef(thing.def);
        }

        public static bool IsExhaustedSubstrateCell(Map map, int cellIndex, TerrainDef substrateDef)
        {
            if (map == null || substrateDef == null || map.terrainGrid == null)
            {
                return false;
            }

            int numCells = map.cellIndices.NumGridCells;
            if (cellIndex < 0 || cellIndex >= numCells)
            {
                return false;
            }

            if (map.fogGrid != null && map.fogGrid.IsFogged(cellIndex))
            {
                return false;
            }

            return map.terrainGrid.TerrainAt(cellIndex) == substrateDef;
        }

        public bool GetCellBool(int index)
        {
            TerrainDef substrateDef = ResolveAmalgamatorProps()?.substrateTerrainDef
                ?? PersonaDefOf.PP_MechanoidSubstrate
                ?? DefDatabase<TerrainDef>.GetNamedSilentFail("PP_MechanoidSubstrate");
            return IsExhaustedSubstrateCell(map, index, substrateDef);
        }

        public Color GetCellExtraColor(int index)
        {
            return Color.white;
        }

        public void MarkForDraw()
        {
            if (map == null || map != Find.CurrentMap)
            {
                return;
            }

            if (Find.ScreenshotModeHandler != null && Find.ScreenshotModeHandler.Active)
            {
                return;
            }

            markedThisFrame = true;
        }

        public void NotifyTerrainChanged()
        {
            drawer?.SetDirty();
        }

        public override void MapComponentUpdate()
        {
            base.MapComponentUpdate();

            if (map == null || map != Find.CurrentMap)
            {
                markedThisFrame = false;
                wasActiveLastFrame = false;
                return;
            }

            if (!markedThisFrame && ShouldDrawForCurrentUiState())
            {
                MarkForDraw();
            }

            if (markedThisFrame)
            {
                if (!wasActiveLastFrame)
                {
                    // Refresh once upon entering overlay mode so dev-mode or external terrain changes always show accurately.
                    Drawer?.SetDirty();
                }

                Drawer?.MarkForDraw();
            }

            drawer?.CellBoolDrawerUpdate();
            wasActiveLastFrame = markedThisFrame;
            markedThisFrame = false;
        }

        private static bool ShouldDrawForCurrentUiState()
        {
            Designator selectedDesignator = Find.DesignatorManager?.SelectedDesignator;
            if (selectedDesignator is Designator_Place placeDesignator && IsAmalgamatorDef(placeDesignator.PlacingDef))
            {
                return true;
            }

            List<object> selected = Find.Selector?.SelectedObjectsListForReading;
            if (selected != null)
            {
                for (int i = 0; i < selected.Count; i++)
                {
                    if (selected[i] is Thing t && IsAmalgamatorThing(t))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
