using System;
using System.Collections.Generic;
using WorldStudio.Core;

namespace WorldStudio.UnityAdapter
{
    /// <summary>
    /// Seams to the engine-neutral pipeline. The adapter only depends on the map contract; the host assigns these once
    /// (editor: [InitializeOnLoadMethod], player: [RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]).
    /// </summary>
    public static class WorldStudioHooks
    {
        /// <summary>(spec JSON, seed) to the final map. A seed below zero means "use the spec's seed".</summary>
        public static Func<string, long, MapData> Generate;
        /// <summary>Map to a QA report as JSON text.</summary>
        public static Func<MapData, string> Validate;
        /// <summary>Navigation graph of the core; lets the test agent play 2D side-view maps.</summary>
        public static Func<MapData, INavGraph> NavGraph;
        /// <summary>Default asset resolver when a component or window gives none.</summary>
        public static Func<MapData, IAssetResolver> Assets;

        public static MapData GenerateOrThrow(string specJson, long seed)
        {
            if (Generate == null) throw new InvalidOperationException("No generator is bound: assign WorldStudioHooks.Generate.");
            MapData m = Generate(specJson, seed);
            if (m == null) throw new InvalidOperationException("The generation hook returned no map.");
            return m;
        }
    }
}
