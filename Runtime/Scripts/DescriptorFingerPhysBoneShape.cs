#if SDK_3104_OR_NEWER
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace Lyuma.Av3Emulator.Runtime
{
    internal sealed class DescriptorFingerPhysBoneShape : MonoBehaviour
    {
        private void OnEnable()
        {
            var collider = GetComponent<VRCPhysBoneCollider>();
            if (!collider)
                return;

            // Clones need their own shape before the SDK registers the collider.
            if (collider.shape == null)
                collider.InitShape();
            Configure(collider.shape, collider.GetRootTransform(), collider.height);
        }

        internal static void Configure(CollisionScene.Shape shape, Transform target, float height)
        {
            if (!target || !target.parent)
                return;

            Vector3 offset = target.localPosition;
            shape.shapeType = CollisionScene.ShapeType.Finger;
            shape.transform0 = target;
            shape.transform1 = target.parent;
            shape.center = offset.normalized * Mathf.Max(0f, height - offset.magnitude);
            shape.maxSize = VRCAvatarDescriptor.COLLIDER_MAX_SIZE;
        }
    }
}
#endif
