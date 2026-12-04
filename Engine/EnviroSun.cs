using UnityEngine;

namespace BetterGraphics.Engine
{
    // Altura do sol pelo objeto Sun do Enviro, que segue o sol também à noite (a luz direcional dele vira a lua, e a
    // altura dela dava "dia" às 21h na 2.0). Sem Enviro (menus) devolve NaN e quem usa cai na hora do relógio.
    internal static class EnviroSun
    {
        // A instância que o próprio Enviro registra (a mesma que o SDK lê): custa quase nada, sem busca na cena.
        internal static Il2Cpp.EnviroSky Sky => Il2Cpp.EnviroSky.instance;

        internal static float ElevationDegrees()
        {
            var sky = Sky;
            if (sky == null) return float.NaN;
            var components = sky.Components;
            Vector3 direction;
            if (components != null && components.Sun != null) direction = (components.Sun.transform.position - sky.transform.position).normalized;
            else if (RenderSettings.sun != null) direction = -RenderSettings.sun.transform.forward;
            else return float.NaN;
            return Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
        }
    }
}
