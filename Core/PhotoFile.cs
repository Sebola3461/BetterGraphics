using System;
using System.Globalization;
using System.IO;

namespace BetterGraphics.Core
{
    public static class PhotoFile
    {
        // Mesmo padrão de data dos prints do jogo, para ficarem em ordem na mesma pasta.
        public static string NextPath(string folder, DateTime when, Func<string, bool> exists)
        {
            string name = when.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-foto";
            string path = Path.Combine(folder, name + ".png");
            for (int copy = 2; exists(path); copy++) path = Path.Combine(folder, name + "-" + copy.ToString(CultureInfo.InvariantCulture) + ".png");
            return path;
        }

        // Grava com outro nome até acabar: uma foto interrompida não vira um PNG que não abre, e uma pronta nunca é tocada.
        public static void Save(string path, Action<Stream> write)
        {
            string unfinished = path + ".parcial";
            var file = new FileStream(unfinished, FileMode.CreateNew, FileAccess.Write);
            try
            {
                using (file) write(file);
                File.Move(unfinished, path);
            }
            catch
            {
                File.Delete(unfinished);
                throw;
            }
        }
    }
}
