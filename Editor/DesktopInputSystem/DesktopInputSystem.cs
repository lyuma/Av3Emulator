using Lyuma.Av3Emulator.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Lyuma.Av3Emulator.Editor
{
	internal static class DesktopInputSystem
	{
		[InitializeOnLoadMethod]
		private static void Register()
		{
			LyumaAv3Runtime.ReadDesktopControls = Read;
		}

		private static (Vector2 Direction, bool Run) Read()
		{
			var keyboard = Keyboard.current;
			if (keyboard != null) {
				Vector2 move = new Vector2(
					(keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
					(keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
				if (move != Vector2.zero)
					return (move, keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
			}
			return (Gamepad.current?.leftStick.ReadValue() ?? Vector2.zero, false);
		}
	}
}
