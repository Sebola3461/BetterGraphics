using System.Collections.Generic;
using System.Text;

namespace BetterGraphics.Core
{
    public static class Effects
    {
        public const string RenderPath = "RenderPath";
        public const string HdrBuffer = "HdrBuffer";
        public const string PostStack = "PostStack";
        public const string Sky = "Sky";
        public const string AmbientLight = "AmbientLight";
        public const string SunLight = "SunLight";
        public const string LocalLights = "LocalLights";
        public const string Reflections = "Reflections";
        public const string Interior = "Interior";
        public const string MapMaterials = "MapMaterials";
        public const string VehicleGlass = "VehicleGlass";
        public const string VehiclePaint = "VehiclePaint";
        public const string Wetness = "Wetness";
        public const string RainFall = "RainFall";
    }

    // Cada efeito tem um dono só: dois módulos mexendo na mesma coisa somam ou desfazem o trabalho um do outro, e
    // desligar deixa de devolver o original. O segundo pedido é recusado na hora do registro.
    public sealed class EffectRegistry
    {
        readonly Dictionary<string, string> _owners = new();

        public string OwnerOf(string effect) => _owners.TryGetValue(effect, out var owner) ? owner : null;

        public bool TryClaimAll(string owner, IEnumerable<string> effects, out string conflict)
        {
            conflict = null;
            foreach (var effect in effects)
            {
                var current = OwnerOf(effect);
                if (current != null && current != owner) { conflict = effect; return false; }
            }
            foreach (var effect in effects) _owners[effect] = owner;
            return true;
        }

        public void ReleaseAll(string owner)
        {
            var mine = new List<string>();
            foreach (var pair in _owners) if (pair.Value == owner) mine.Add(pair.Key);
            foreach (var effect in mine) _owners.Remove(effect);
        }

        public string Describe()
        {
            var text = new StringBuilder();
            foreach (var pair in _owners) text.Append(pair.Key).Append('=').Append(pair.Value).Append(' ');
            return text.Length == 0 ? "(nenhum)" : text.ToString().TrimEnd();
        }
    }
}
