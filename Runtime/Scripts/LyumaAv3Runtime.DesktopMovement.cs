using System;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

[assembly: InternalsVisibleTo("lyuma.av3emulator.DesktopInputSystem")]

namespace Lyuma.Av3Emulator.Runtime
{
	public partial class LyumaAv3Runtime
	{
		internal static Func<(Vector2 Direction, bool Run)> ReadDesktopControls;
		internal static Func<bool> DesktopGameViewHasFocus = () =>
			Application.isFocused && EditorWindow.focusedWindow?.GetType().Name == "GameView";

		private Vector2 desktopOscAxes;
		private bool desktopOscForward, desktopOscBackward, desktopOscLeft, desktopOscRight, desktopOscRun;
		private bool desktopMovementOwnsVelocity;
		private LyumaAv3Osc desktopOscSource;
		private int desktopOscPort;
#if ENABLE_LEGACY_INPUT_MANAGER
		private static bool legacyGamepadAxesAvailable = true;
#endif

		private bool UseDesktopMovement => emulator && emulator.PreviewDesktopMovement &&
			AvatarSyncSource == this && IsLocal && !VRMode;

		private static float NormalizeDesktopOscAxis(float value)
		{
			if (float.IsNaN(value) || float.IsInfinity(value))
				return 0f;
			return Mathf.Sign(value) * Mathf.Clamp01((Mathf.Abs(value) - 0.1f) / 0.9f);
		}

		private bool TrySetDesktopOscInput(string name, float axis, bool pressed, LyumaAv3Osc source)
		{
			switch (name) {
			case "Horizontal":
			case "Vertical":
			case "MoveForward":
			case "MoveBackward":
			case "MoveLeft":
			case "MoveRight":
			case "Run":
				break;
			default:
				return false;
			}

			if (!ReferenceEquals(desktopOscSource, source) || (source != null && source.udpPort != desktopOscPort))
				ClearDesktopOscInput();
			desktopOscSource = source;
			desktopOscPort = source != null ? source.udpPort : 0;
			switch (name) {
			case "Horizontal": desktopOscAxes.x = NormalizeDesktopOscAxis(axis); break;
			case "Vertical": desktopOscAxes.y = NormalizeDesktopOscAxis(axis); break;
			case "MoveForward": desktopOscForward = pressed; break;
			case "MoveBackward": desktopOscBackward = pressed; break;
			case "MoveLeft": desktopOscLeft = pressed; break;
			case "MoveRight": desktopOscRight = pressed; break;
			case "Run": desktopOscRun = pressed; break;
			}
			return true;
		}

		private void ClearDesktopOscInput()
		{
			desktopOscAxes = Vector2.zero;
			desktopOscForward = desktopOscBackward = desktopOscLeft = desktopOscRight = desktopOscRun = false;
			desktopOscSource = null;
		}

		private void ResetDesktopMovement()
		{
			ClearDesktopOscInput();
			ReleaseDesktopVelocity();
		}

		private void ReleaseDesktopVelocity()
		{
			if (desktopMovementOwnsVelocity)
				Velocity = new Vector3(0f, Velocity.y, 0f);
			desktopMovementOwnsVelocity = false;
		}

		private bool IsDesktopControlTarget()
		{
			if (emulator != LyumaAv3Emulator.emulatorInstance || !DesktopGameViewHasFocus())
				return false;

			GameObject selected = Selection.activeGameObject;
			var descriptor = selected != null ? selected.GetComponentInParent<VRCAvatarDescriptor>() : null;
			var selectedRuntime = descriptor != null ? GetRuntimeForAnimator(descriptor.GetComponent<Animator>()) : null;
			if (selectedRuntime != null && selectedRuntime.emulator == emulator &&
				selectedRuntime.AvatarSyncSource == selectedRuntime && selectedRuntime.isActiveAndEnabled)
				return selectedRuntime == this;

			return emulator.runtimes.FirstOrDefault(runtime => runtime != null && runtime.isActiveAndEnabled &&
				runtime.AvatarSyncSource == runtime) == this;
		}

		private static (Vector2 Direction, bool Run) ReadLegacyDesktopControls()
		{
#if ENABLE_LEGACY_INPUT_MANAGER
			Vector2 move = new Vector2(
				(Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
				(Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
			if (move == Vector2.zero && legacyGamepadAxesAvailable) {
				try {
					move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
				} catch (ArgumentException) {
					legacyGamepadAxesAvailable = false;
					Debug.LogWarning("Desktop gamepad movement needs the legacy Horizontal and Vertical input axes.");
				}
			}
			return (move, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
#else
			return default;
#endif
		}

		private void UpdateDesktopMovement(float deltaTime)
		{
			if (!UseDesktopMovement || !Grounded || Seated || InStation || LocomotionIsDisabled) {
				ResetDesktopMovement();
				return;
			}

			if (!ReferenceEquals(desktopOscSource, null) && (!desktopOscSource ||
				desktopOscSource.udpPort != desktopOscPort || !desktopOscSource.ReceivesDesktopInput(avadesc)))
				ClearDesktopOscInput();

			var (direction, run) = IsDesktopControlTarget()
				? (ReadDesktopControls?.Invoke() ?? ReadLegacyDesktopControls()) : default;
			if (direction == Vector2.zero) {
				Vector2 axes = desktopOscAxes + new Vector2(
					(desktopOscRight ? 1 : 0) - (desktopOscLeft ? 1 : 0),
					(desktopOscForward ? 1 : 0) - (desktopOscBackward ? 1 : 0));
				direction = new Vector2(Mathf.Clamp(axes.x, -1f, 1f), Mathf.Clamp(axes.y, -1f, 1f));
				run = desktopOscRun || !animator.isHuman;
			}

			if (direction == Vector2.zero) {
				ReleaseDesktopVelocity();
				return;
			}

			direction = Vector2.ClampMagnitude(direction, 1f);
			Velocity = new Vector3(direction.x * 2f, Velocity.y, direction.y * (run ? 4f : 2f));
			desktopMovementOwnsVelocity = true;

			if (!emulator.MoveAvatarRoot)
				return;

			Transform root = avadesc.transform;
			Quaternion heading = Quaternion.Euler(0f, root.eulerAngles.y, 0f);
			Vector3 displacement = heading * (new Vector3(Velocity.x, 0f, Velocity.z) * deltaTime);
			root.position += displacement;

			// New non-local clones start at the travelled position.
			if (OriginalSourceClone != null && OriginalSourceClone != this)
				OriginalSourceClone.avadesc.transform.position += displacement;
			foreach (GameObject clone in NonLocalClones) {
				if (clone != null)
					clone.transform.position += displacement;
			}
		}
	}
}
