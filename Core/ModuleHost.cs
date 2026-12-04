using System;
using System.Collections.Generic;
using System.Text;

namespace BetterGraphics.Core
{
    // Ciclo de vida único dos módulos: o plano (preset + ajustes avançados) diz o nível de cada um, e o host liga,
    // troca de nível ou desliga. Módulo novo só precisa ser registrado; nenhuma lista à mão.
    public sealed class ModuleHost
    {
        // Tick guardado como delegate: passar o método do módulo direto ao Run criaria um delegate novo por quadro.
        sealed class Slot
        {
            public IGraphicsModule Module;
            public Action Tick;
            public ModuleTier Tier;
            public bool Faulted;
        }

        static readonly IReadOnlyDictionary<string, ModuleTier> EmptyPlan = new Dictionary<string, ModuleTier>();

        readonly List<Slot> _slots = new();
        readonly EffectRegistry _effects;
        readonly FrameBudget _budget;
        readonly ILog _log;
        IReadOnlyDictionary<string, ModuleTier> _plan = EmptyPlan;

        public ModuleHost(EffectRegistry effects, FrameBudget budget, ILog log)
        {
            _effects = effects;
            _budget = budget;
            _log = log;
        }

        public bool Enabled { get; private set; }

        public bool Register(IGraphicsModule module)
        {
            if (_slots.Exists(s => s.Module.Id == module.Id))
            {
                _log.Warn($"Módulo {module.Id} registrado duas vezes; o segundo foi ignorado");
                return false;
            }
            if (!_effects.TryClaimAll(module.Id, module.Effects, out var conflict))
            {
                _log.Warn($"Módulo {module.Id} recusado: o efeito {conflict} já é de {_effects.OwnerOf(conflict)}");
                return false;
            }
            _slots.Add(new Slot { Module = module, Tick = module.Tick });
            return true;
        }

        // Um plano novo também dá outra chance a módulo que falhou (o jogador mexeu no preset).
        public void SetPlan(IReadOnlyDictionary<string, ModuleTier> plan)
        {
            _plan = plan ?? EmptyPlan;
            foreach (var slot in _slots) slot.Faulted = false;
            if (Enabled) Apply();
        }

        public void SetEnabled(bool enabled)
        {
            if (enabled == Enabled) return;
            Enabled = enabled;
            if (enabled) Apply();
            else DisableAll();
        }

        public void Dispatch(GameStateChange change)
        {
            if (change == GameStateChange.None) return;
            foreach (var slot in _slots)
                if (slot.Tier != ModuleTier.Off && !_budget.Run(slot.Module.Id, () => slot.Module.OnGameStateChanged(change)))
                    Fault(slot);
        }

        public void Tick()
        {
            foreach (var slot in _slots)
                if (slot.Tier != ModuleTier.Off && !_budget.Run(slot.Module.Id, slot.Tick))
                    Fault(slot);
        }

        void Apply()
        {
            foreach (var slot in _slots)
            {
                var target = TargetOf(slot);
                if (target == slot.Tier) continue;
                if (target == ModuleTier.Off) Deactivate(slot);
                else Activate(slot, target);
            }
        }

        ModuleTier TargetOf(Slot slot)
        {
            if (slot.Faulted) return ModuleTier.Off;
            return _plan.TryGetValue(slot.Module.Id, out var tier) ? tier : ModuleTier.Off;
        }

        // Trocar de nível passa por Disable: o Enable seguinte guarda o original de novo, e o original tem de ser o do
        // jogo, não o do nível anterior.
        void Activate(Slot slot, ModuleTier tier)
        {
            if (slot.Tier != ModuleTier.Off) Deactivate(slot);
            if (_budget.Run(slot.Module.Id + ".Enable", () => slot.Module.Enable(tier))) slot.Tier = tier;
            else Fault(slot);
        }

        void Deactivate(Slot slot)
        {
            _budget.Run(slot.Module.Id + ".Disable", slot.Module.Disable);
            slot.Tier = ModuleTier.Off;
        }

        // Módulo com erro sai de cena e devolve o original: imagem errada é pior que efeito a menos.
        void Fault(Slot slot)
        {
            slot.Faulted = true;
            _log.Warn($"Módulo {slot.Module.Id} desligado depois de um erro (volta ao trocar o preset)");
            Deactivate(slot);
        }

        void DisableAll()
        {
            for (int i = _slots.Count - 1; i >= 0; i--)
                if (_slots[i].Tier != ModuleTier.Off) Deactivate(_slots[i]);
        }

        public string Describe()
        {
            var text = new StringBuilder();
            text.AppendLine($"ligado {Enabled}");
            foreach (var slot in _slots)
            {
                _plan.TryGetValue(slot.Module.Id, out var planned);
                text.AppendLine($"  {slot.Module.Id}: nível {slot.Tier} (plano {planned}){(slot.Faulted ? " FALHOU" : "")} | {slot.Module.Describe()}");
            }
            text.Append("  efeitos: ").Append(_effects.Describe());
            return text.ToString();
        }
    }
}
