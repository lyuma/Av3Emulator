#if UNITY_STANDALONE
using System;
using System.Reflection;
using UnityEngine;
using VRC.Dynamics;

namespace Lyuma.Av3Emulator.Runtime
{
	internal static class AvatarConstraintRegistration
	{
		private const BindingFlags StaticMethods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
		private const BindingFlags InstanceMethods = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
		private static readonly Assembly Dynamics = typeof(ContactBase).Assembly;
		private static readonly Type Constraint = Dynamics.GetType("VRC.Dynamics.VRCConstraintBase");
		private static readonly Type Manager = Dynamics.GetType("VRC.Dynamics.VRCConstraintManager");
		private static readonly MethodInfo Setup = Constraint?.GetMethod("SetupAvatarConstraint", InstanceMethods, null,
			new[] { typeof(Transform), typeof(VRCPhysBoneBase[]), typeof(Animator), typeof(bool) }, null);
		private static readonly MethodInfo IsRegistered = FindManagerMethod("IsConstraintRegistered");
		private static readonly MethodInfo Unregister = FindManagerMethod("UnregisterConstraint");
		private static readonly MethodInfo Register = FindManagerMethod("RegisterConstraint");

		private static MethodInfo FindManagerMethod(string name)
		{
			return Constraint == null ? null : Manager?.GetMethod(name, StaticMethods, null, new[] { Constraint }, null);
		}

		internal static void Initialize(Transform root, Animator animator)
		{
			if (Setup == null || IsRegistered == null || Unregister == null || Register == null)
				return;

			var constraints = root.GetComponentsInChildren(Constraint, true);
			if (constraints.Length == 0)
				return;

			var setupArguments = new object[] { root, root.GetComponentsInChildren<VRCPhysBoneBase>(true), animator, false };
			var registrationArguments = new object[1];
			var register = new bool[constraints.Length];

			// SDK removal swaps in the last entry. Detach all constraints before restoring hierarchy order.
			for (int i = 0; i < constraints.Length; i++) {
				var constraint = constraints[i];
				registrationArguments[0] = constraint;
				try {
					bool wasRegistered = (bool)IsRegistered.Invoke(null, registrationArguments);
					if (wasRegistered)
						Unregister.Invoke(null, registrationArguments);
					register[i] = wasRegistered || constraint.gameObject.activeInHierarchy;
				} catch (TargetInvocationException error) {
					Debug.LogException(error.InnerException ?? error, constraint);
					constraints[i] = null;
				}
			}

			for (int i = 0; i < constraints.Length; i++) {
				var constraint = constraints[i];
				if (!constraint)
					continue;

				registrationArguments[0] = constraint;
				try {
					try {
						Setup.Invoke(constraint, setupArguments);
					} finally {
						// Inactive objects that have never registered can do so when first activated.
						if (register[i])
							Register.Invoke(null, registrationArguments);
					}
				} catch (TargetInvocationException error) {
					Debug.LogException(error.InnerException ?? error, constraint);
				}
			}
		}
	}
}
#endif
