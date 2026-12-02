#if SDK_3104_OR_NEWER
using VRC.SDK3.Dynamics.Contact.Components;

namespace Lyuma.Av3Emulator.Runtime
{
    internal sealed class DescriptorFingerContactSender : VRCContactSender
    {
        protected override void PerformShapeUpdate()
        {
            base.PerformShapeUpdate();

            DescriptorFingerPhysBoneShape.Configure(shape, GetRootTransform(), height);
        }
    }
}
#endif
