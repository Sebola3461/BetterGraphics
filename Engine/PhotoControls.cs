using BetterGraphics.Core;
using UnityEngine;

namespace BetterGraphics.Engine
{
    internal enum PhotoExitKey { None, Escape, Shortcut }

    // Durante a foto o SDK esconde o teclado do jogo inteiro, e isso inclui a leitura normal dos atalhos: aqui a tecla é
    // lida por baixo do bloqueio.
    internal sealed class PhotoControls
    {
        const int TurnButton = 0, PanButton = 1, NoButton = -1;
        const float ClickToleranceInScreenHeights = 0.006f;

        readonly Atalho _toggle;
        int _dragButton = NoButton;
        Vector3 _lastCursor;
        bool _typedLastFrame;
        float _dragged;

        internal PhotoControls(System.Action toggle) =>
            _toggle = Atalhos.Registrar(Settings.MainCategory, "Foto", "Modo foto", "Ctrl+Alt+F12", toggle, "Abre e fecha o modo foto");

        internal Atalho Shortcut => _toggle;

        // O atalho de abrir também fecha, com os modificadores dele: F12 sozinho é a captura da Steam.
        // O Esc que sai de um campo de texto pode tirá-lo de foco antes desta leitura: por isso vale também o quadro anterior.
        internal PhotoExitKey ReadExit()
        {
            bool typing = Atalhos.Digitando() || Atalhos.Pausado, blocked = typing || _typedLastFrame;
            _typedLastFrame = typing;
            if (blocked) return PhotoExitKey.None;
            if (TogglePressed(_toggle.Combinacao)) return PhotoExitKey.Shortcut;
            return Teclado.TeclaDesceu(KeyCode.Escape) ? PhotoExitKey.Escape : PhotoExitKey.None;
        }

        // Ponto da tela em que o jogador clicou sem arrastar, neste quadro.
        internal Vector2? Clicked { get; private set; }

        internal void Release() => _dragButton = NoButton;

        internal void Apply(PhotoCameraRig rig)
        {
            Clicked = null;
            // O Windows entrega a roda à janela sob o cursor, mesmo com outra em foco.
            if (!Application.isFocused)
            {
                Release();
                return;
            }
            Drag(rig);
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f && _dragButton == NoButton && !PhotoPointer.OverInterface(Input.mousePosition)) rig.Dolly(wheel);
        }

        // O arrasto vale do começo ao fim onde começou: quem puxa uma barra do painel para fora dele não gira a câmera.
        void Drag(PhotoCameraRig rig)
        {
            var cursor = Input.mousePosition;
            if (_dragButton == NoButton)
            {
                int pressed = Input.GetMouseButtonDown(TurnButton) ? TurnButton : Input.GetMouseButtonDown(PanButton) ? PanButton : NoButton;
                if (pressed != NoButton && !PhotoPointer.OverInterface(cursor))
                {
                    _dragButton = pressed;
                    _dragged = 0f;
                }
            }
            else if (Input.GetMouseButton(_dragButton))
            {
                var moved = (cursor - _lastCursor) / Screen.height;
                var drag = new System.Numerics.Vector2(moved.x, moved.y);
                _dragged += drag.Length();
                if (_dragButton == TurnButton) rig.Turn(drag);
                else rig.Pan(drag);
            }
            else
            {
                if (_dragButton == TurnButton && _dragged < ClickToleranceInScreenHeights) Clicked = cursor;
                Release();
            }
            _lastCursor = cursor;
        }

        static bool TogglePressed(Combinacao keys) =>
            !keys.Vazia && Teclado.TeclaDesceu(keys.Tecla)
            && (!keys.Ctrl || EitherHeld(KeyCode.LeftControl, KeyCode.RightControl))
            && (!keys.Alt || EitherHeld(KeyCode.LeftAlt, KeyCode.RightAlt))
            && (!keys.Shift || EitherHeld(KeyCode.LeftShift, KeyCode.RightShift));

        static bool EitherHeld(KeyCode left, KeyCode right) => Teclado.TeclaSegurada(left) || Teclado.TeclaSegurada(right);
    }
}
