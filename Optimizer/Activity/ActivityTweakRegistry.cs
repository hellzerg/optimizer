using System;
using System.Collections.Generic;

namespace Optimizer
{
    internal sealed class ActivityTweakDefinition
    {
        internal string Id { get; set; }
        internal string DisplayName { get; set; }
        internal string Description { get; set; }
        internal string Category { get; set; }
    }

    /// <summary>In-memory registry of stable tweak IDs, independent of translated control text.</summary>
    internal static class ActivityTweakRegistry
    {
        static readonly object Sync = new object();
        static readonly Dictionary<string, ActivityTweakDefinition> Definitions =
            new Dictionary<string, ActivityTweakDefinition>(StringComparer.OrdinalIgnoreCase);

        internal static void Register(ActivityTweakDefinition definition)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.Id)) return;
            lock (Sync) Definitions[definition.Id] = definition;
        }

        internal static ActivityTweakDefinition Get(string id)
        {
            lock (Sync)
            {
                ActivityTweakDefinition definition;
                return Definitions.TryGetValue(id ?? string.Empty, out definition) ? definition : null;
            }
        }
    }
}
