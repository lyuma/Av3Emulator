/* Copyright (c) 2023 Dreadrith, Lyuma and Av3Emulator authors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE. */
using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using VRC.SDK3.Avatars.Components;
using System.Reflection;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace Lyuma.Av3Emulator.Runtime
{
	public class DescriptorCollidersSendersHelper {

		#region Descriptor Colliders & Senders emulation

		public enum DescriptorExtractionType
		{
			None = 0,
			CollidersOnly = 1 << 0,
			SendersOnly = 1 << 1,
			CollidersAndSenders = ~0,
		}
		public static void ExtractDescriptorColliders(VRCAvatarDescriptor descriptor, DescriptorExtractionType extractionType)
		{
			var animator = descriptor.GetComponent<Animator>();
			if (!animator)
			{
				Debug.LogError($"No animator found on {descriptor.gameObject.name}; Can't extract descriptor colliders.");
				return;
			}

			FieldInfo allowCollisionField = typeof(VRCPhysBoneBase).GetField("allowCollision");
			FieldInfo collisionFilterField = typeof(VRCPhysBoneBase).GetField("collisionFilter");
			FieldInfo filterAllowSelfField = collisionFilterField != null ? collisionFilterField.FieldType.GetField("allowSelf") : null;

			bool AllowsSelfCollision(VRCPhysBone pb)
			{
				if (collisionFilterField == null)
					return (bool) allowCollisionField.GetValue(pb);

				switch ((int) allowCollisionField.GetValue(pb))
				{
					default: return false;
					case 1: return true;
					case 2: return (bool) filterAllowSelfField.GetValue(collisionFilterField.GetValue(pb));

				}
			}

			List<VRCPhysBoneCollider> createdColliders = new List<VRCPhysBoneCollider>();
			var collidingBones = descriptor.GetComponentsInChildren<VRCPhysBone>().Where(AllowsSelfCollision);
			Transform generatedRoot = null;

			void ExtractCollider(VRCAvatarDescriptor.ColliderConfig config, HumanBodyBones matchedBone, string collisionName, bool isSenderOnly = false)
			{
				if (config.state != VRCAvatarDescriptor.ColliderConfig.State.Disabled)
				{
					var target = config.transform;

					if (target)
					{
						bool isFinger = IsFingerBone(matchedBone);
						if (isFinger && !target.parent)
							return;
#if SDK_3104_OR_NEWER
						bool useFingerShape = isFinger;
#else
						bool useFingerShape = false;
#endif
						Vector3 localOffset = Vector3.zero;
						if (isFinger && !useFingerShape)
						{
							localOffset = target.localPosition;
							target = target.parent;
						}

						var addCollider = !isSenderOnly && extractionType.HasFlag(DescriptorExtractionType.CollidersOnly);
						var addSender = extractionType.HasFlag(DescriptorExtractionType.SendersOnly);
						if (!target || (!addCollider && !addSender)) return;

						if (generatedRoot == null)
						{
							generatedRoot = new GameObject("Av3Emulator Contacts") { tag = "EditorOnly" }.transform;
							generatedRoot.SetParent(descriptor.transform, false);
						}
						var generatedObject = new GameObject(matchedBone.ToString());
						generatedObject.transform.SetParent(generatedRoot, false);
						if (useFingerShape)
							generatedObject.SetActive(false);
						if (addCollider)
						{
							var collider = generatedObject.AddComponent<VRCPhysBoneCollider>();
							collider.radius = config.radius;
							collider.height = config.height;
							collider.position = config.position + localOffset;
							collider.rotation = config.rotation;
							collider.rootTransform = target;
							collider.shapeType = VRCPhysBoneColliderBase.ShapeType.Capsule;
#if SDK_3104_OR_NEWER
							if (useFingerShape)
								generatedObject.AddComponent<DescriptorFingerPhysBoneShape>();
#endif
							createdColliders.Add(collider);
						}

						if (addSender)
						{
#if SDK_3104_OR_NEWER
							var sender = useFingerShape
								? generatedObject.AddComponent<DescriptorFingerContactSender>()
								: generatedObject.AddComponent<VRCContactSender>();
#else
							var sender = generatedObject.AddComponent<VRCContactSender>();
#endif
							sender.radius = config.radius;
							sender.height = config.height;
							sender.position = config.position + localOffset;
							sender.rotation = config.rotation;
							sender.rootTransform = target;
							sender.shapeType = ContactBase.ShapeType.Capsule;
							sender.collisionTags.Add(collisionName);
							if (HasMirrorBone(matchedBone))
								sender.collisionTags.Add(collisionName + (IsLeftBone(matchedBone) ? "L" : "R"));
						}
						if (useFingerShape)
							generatedObject.SetActive(true);
					}
				}
			}

			void ExtractFinger(VRCAvatarDescriptor.ColliderConfig config, HumanBodyBones matchedBone,
				string collisionName, int fingerIndex, bool isLeft)
			{
#if SDK_3104_OR_NEWER
				if (config.state == VRCAvatarDescriptor.ColliderConfig.State.Automatic && animator.isHuman)
					config = VRCAvatarDescriptor.CalcFingerCollider(animator, fingerIndex, isLeft);
#endif
				ExtractCollider(config, matchedBone, collisionName);
			}

			ExtractCollider(descriptor.collider_head, HumanBodyBones.Head, "Head", true);
			ExtractCollider(descriptor.collider_torso, HumanBodyBones.Chest, "Torso", true);
			ExtractCollider(descriptor.collider_footR, HumanBodyBones.RightToes, "Foot", true);
			ExtractCollider(descriptor.collider_footL, HumanBodyBones.LeftToes, "Foot", true);
			ExtractCollider(descriptor.collider_handR, HumanBodyBones.RightHand, "Hand");
			ExtractFinger(descriptor.collider_fingerLittleR, HumanBodyBones.RightLittleIntermediate, "FingerLittle", 3, false);
			ExtractFinger(descriptor.collider_fingerIndexR, HumanBodyBones.RightIndexIntermediate, "FingerIndex", 0, false);
			ExtractFinger(descriptor.collider_fingerMiddleR, HumanBodyBones.RightMiddleIntermediate, "FingerMiddle", 1, false);
			ExtractFinger(descriptor.collider_fingerRingR, HumanBodyBones.RightRingIntermediate, "FingerRing", 2, false);
			ExtractCollider(descriptor.collider_handL, HumanBodyBones.LeftHand, "Hand");
			ExtractFinger(descriptor.collider_fingerLittleL, HumanBodyBones.LeftLittleIntermediate, "FingerLittle", 3, true);
			ExtractFinger(descriptor.collider_fingerIndexL, HumanBodyBones.LeftIndexIntermediate, "FingerIndex", 0, true);
			ExtractFinger(descriptor.collider_fingerMiddleL, HumanBodyBones.LeftMiddleIntermediate, "FingerMiddle", 1, true);
			ExtractFinger(descriptor.collider_fingerRingL, HumanBodyBones.LeftRingIntermediate, "FingerRing", 2, true);

			if (extractionType.HasFlag( DescriptorExtractionType.CollidersOnly))
				foreach (var p in collidingBones)
					p.colliders.AddRange(createdColliders);
		}

		internal static Transform SmartGetBone(Animator animator, HumanBodyBones humanBone)
		{
			int boneIndex = (int)humanBone;
			Transform b = animator.GetBoneTransform((HumanBodyBones)boneIndex);
			if (b) return b;

			if (IsFingerBone(humanBone) && boneIndex%3 != 0)
				b = SmartGetBone(animator, (HumanBodyBones)(--boneIndex));
			else if (IsToeBone(humanBone))
			{
				boneIndex -= 14;
				b = animator.GetBoneTransform((HumanBodyBones)boneIndex);
			}

			return b;
		}

		internal static bool IsFingerBone(HumanBodyBones bone) => (int)bone >= 24 && (int)bone <= 53;
		internal static bool IsToeBone(HumanBodyBones bone) => (int) bone == 19 || (int) bone == 20;
		internal static bool IsLeftBone(HumanBodyBones bone) => bone.ToString().Contains("Left");

		internal static bool HasMirrorBone(HumanBodyBones bone)
		{
			string name = bone.ToString();
			return name.Contains("Left") || name.Contains("Right");
		}
		#endregion
	}
}
