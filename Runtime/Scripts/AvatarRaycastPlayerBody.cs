using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.SDK3.Avatars.Components;

namespace Lyuma.Av3Emulator.Runtime
{
	internal sealed class AvatarRaycastPlayerBody : MonoBehaviour
	{
		private const string RemoteLayer = "Player";
		private const string LocalLayer = "PlayerLocal";
		private const float Height = 1.65f;
		private const float Radius = 0.20f;
		private static readonly Vector3 Center = new Vector3(0f, 0.85f, 0f);

		private static readonly Type Raycast = typeof(VRCAvatarDescriptor).Assembly
			.GetType("VRC.SDK3.Avatars.Components.VRCRaycast");
		private static readonly PropertyInfo Version = Raycast?.GetProperty("Version");
		private static readonly object PlayerRaycastVersion = Version?.PropertyType.GetField("Version_1_1")?.GetValue(null);
		private static readonly PropertyInfo CollisionMode = Raycast?.GetProperty("RaycastCollisionMode");
		private static readonly PropertyInfo CustomLayers = Raycast?.GetProperty("CustomCollisionLayers");

		internal static bool HasPlayerLayers =>
			LayerMask.NameToLayer(LocalLayer) >= 0 && LayerMask.NameToLayer(RemoteLayer) >= 0;

		internal static bool IsRequired(VRCAvatarDescriptor avatar)
		{
			if (PlayerRaycastVersion == null || CollisionMode == null || CustomLayers == null)
				return false;

			int playerMask = LayerMask.GetMask(LocalLayer, RemoteLayer);
			foreach (var ray in avatar.GetComponentsInChildren(Raycast, true)) {
				if (!Equals(Version.GetValue(ray), PlayerRaycastVersion))
					continue;
				var mode = CollisionMode.GetValue(ray)?.ToString();
				if (mode == "HitPlayers" || mode == "HitWorldsAndPlayers"
					|| (mode == "HitCustomLayers" && CustomLayers.GetValue(ray) is LayerMask layers
						&& (layers.value & playerMask) != 0))
					return true;
			}
			return false;
		}

		private LyumaAv3Runtime runtime;
		private Collider bodyCollider;

		private static LyumaAv3Emulator EmulatorFor(LyumaAv3Runtime avatarRuntime)
		{
			if (avatarRuntime.emulator)
				return avatarRuntime.emulator;
			return avatarRuntime.AvatarSyncSource != null ? avatarRuntime.AvatarSyncSource.emulator : null;
		}

		internal static AvatarRaycastPlayerBody TryCreate(LyumaAv3Runtime avatarRuntime)
		{
			var emulator = EmulatorFor(avatarRuntime);
			if (!emulator || !emulator.isActiveAndEnabled || !emulator.PlayerRaycastPreviewRequired
				|| emulator.DisableAvatarDynamicsIntegration || !avatarRuntime.avadesc)
				return null;

			bool local = avatarRuntime.IsLocal;
			int layer = LayerMask.NameToLayer(local ? LocalLayer : RemoteLayer);
			if (layer < 0)
				return null;

			// Keep the standing body independent of avatar scale and visual clone offsets.
			var avatar = avatarRuntime.avadesc.transform;
			var body = new GameObject("AV3 Player Body (" + avatar.name + ")") {
				hideFlags = HideFlags.HideInHierarchy,
				layer = layer
			};
			SceneManager.MoveGameObjectToScene(body, avatar.gameObject.scene);
			body.transform.position = avatar.position;
			var preview = body.AddComponent<AvatarRaycastPlayerBody>();
			preview.runtime = avatarRuntime;
			preview.bodyCollider = AddCollider(body, local);
			return preview;
		}

		private static Collider AddCollider(GameObject body, bool local)
		{
			if (local) {
				var controller = body.AddComponent<CharacterController>();
				controller.center = Center;
				controller.height = Height;
				controller.radius = Radius;
				controller.skinWidth = 0.02f;
				return controller;
			}

			var capsule = body.AddComponent<CapsuleCollider>();
			capsule.center = Center;
			capsule.height = Height;
			capsule.radius = Radius;
			capsule.isTrigger = true;
			return capsule;
		}

		private void LateUpdate()
		{
			if (!runtime || !runtime.avadesc) {
				Destroy(gameObject);
				return;
			}

			var emulator = EmulatorFor(runtime);
			bool active = runtime.isActiveAndEnabled && emulator && emulator.isActiveAndEnabled
				&& emulator.PlayerRaycastPreviewRequired && !emulator.DisableAvatarDynamicsIntegration;
			if (active)
				transform.position = runtime.avadesc.transform.position;
			bodyCollider.enabled = active;
		}
	}
}
