using System;
using System.Collections.Generic;
using System.IO;
using BetterGraphics.Core;
using MelonLoader.Utils;
using UnityEngine;

namespace BetterGraphics.Engine
{
    // Laboratório (jogo aberto com --graficos-lab): lê comandos de UserData/GraficosLab/cmd.txt e responde em resp.txt.
    // O protocolo é o da 2.0, porque lab\lab.py, bench.py, ronda.py e companhia dependem dele; os comandos estão em
    // LabCommands.
    internal sealed class Lab
    {
        const float PollIntervalS = 0.25f;

        readonly LabQueue _queue = new();
        readonly List<float> _frames = new();
        string _commandFile, _responseFile;
        float _nextPoll;
        float _windowEnd = -1f;
        Action<List<float>> _windowDone;

        internal static bool Requested => Array.Exists(Environment.GetCommandLineArgs(), a => a == "--graficos-lab");

        internal bool Active { get; private set; }
        internal string Folder { get; private set; }
        internal string PrintsFolder { get; private set; }
        internal LabCommands Commands { get; private set; }
        internal LabCamera Camera { get; } = new();

        internal void Start(BetterGraphicsMod mod)
        {
            if (!Requested) return;
            Active = true;
            Folder = Path.Combine(MelonEnvironment.UserDataDirectory, "GraficosLab");
            PrintsFolder = Path.Combine(Folder, "prints");
            Directory.CreateDirectory(PrintsFolder);
            _commandFile = Path.Combine(Folder, "cmd.txt");
            _responseFile = Path.Combine(Folder, "resp.txt");
            if (File.Exists(_commandFile)) File.Delete(_commandFile);
            File.WriteAllText(_responseFile, $"lab iniciado {DateTime.Now:HH:mm:ss}\n");
            Commands = new LabCommands(mod, this);
            // Sem isto a Unity pausa quando a janela perde o foco, e os comandos param.
            Application.runInBackground = true;
            ModLog.Info("Laboratório ativo: " + Folder);
        }

        internal void Respond(string line)
        {
            try { File.AppendAllText(_responseFile, line + "\n"); }
            catch (IOException) { /* lab.py lendo o arquivo ao mesmo tempo: a linha se perde, o lote segue */ }
            catch (UnauthorizedAccessException) { /* idem */ }
        }

        // Janela de medida: guarda o tempo de cada quadro por N segundos e entrega a lista no fim.
        internal Func<bool> MeasureFrames(float seconds, Action<List<float>> done)
        {
            _frames.Clear();
            _windowEnd = Time.unscaledTime + seconds;
            _windowDone = done;
            return () => _windowEnd < 0f;
        }

        internal void Update()
        {
            if (!Active) return;
            if (!Application.runInBackground) Application.runInBackground = true;
            // Um erro aqui não pode impedir o Pump: com a fila parada o lab.py esperaria o "fim" para sempre.
            try
            {
                CollectFrame();
                Commands.KeepUiHidden();
            }
            catch (Exception error) { Respond("erro lab: " + error.Message); }
            if (Time.unscaledTime >= _nextPoll)
            {
                _nextPoll = Time.unscaledTime + PollIntervalS;
                ReadCommandFile();
            }
            _queue.Pump(Time.unscaledTime, Commands.Execute, Respond);
        }

        internal void LateUpdate()
        {
            if (Active) Camera.Place();
        }

        void CollectFrame()
        {
            if (_windowEnd < 0f) return;
            _frames.Add(Time.unscaledDeltaTime * 1000f);
            if (Time.unscaledTime < _windowEnd) return;
            _windowEnd = -1f;
            _windowDone?.Invoke(new List<float>(_frames));
        }

        void ReadCommandFile()
        {
            try
            {
                // Renomear antes de ler: o que o lab.py gravar depois cai num cmd.txt novo, sem se perder no Delete. Um .lendo
                // que sobrou é de uma leitura recusada (antivírus ou o próprio lab.py com o arquivo aberto) e vem primeiro.
                string reading = _commandFile + ".lendo";
                if (!File.Exists(reading))
                {
                    if (!File.Exists(_commandFile)) return;
                    File.Move(_commandFile, reading, true);
                }
                _queue.Load(File.ReadAllLines(reading));
                File.Delete(reading);
            }
            catch (IOException) { /* arquivo em uso pelo lab.py: tenta de novo na próxima leitura */ }
            catch (UnauthorizedAccessException) { /* idem, no Windows o arquivo aberto pode recusar o Move */ }
        }
    }
}
