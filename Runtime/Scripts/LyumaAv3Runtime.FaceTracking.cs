#if AV3_NATIVE_FACE_TRACKING
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Descriptor = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor;
using FaceSet = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.FaceTrackingBlendshapesSet;
using FaceSetBehaviour = VRC.SDKBase.VRC_AnimatorFaceTrackingBlendshapesSet;
using Key = VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.FaceTrackingKey;

[assembly: InternalsVisibleTo("lyuma.av3emulator.Editor")]

namespace Lyuma.Av3Emulator.Runtime
{
    public partial class LyumaAv3Runtime
    {
        [HideInInspector] public bool PreviewFaceTracking;

        private bool SupportsNativeFaceTracking => avadesc && avadesc.enableFaceTracking && avadesc.useAllTrackingKeys;

        internal bool CanPreviewNativeFaceTracking =>
            isActiveAndEnabled && IsLocal && !IsMirrorClone && !IsShadowClone && SupportsNativeFaceTracking;

        public bool UserEyeTracking => UserFaceTracking;

        public bool UserFaceTracking
        {
            get
            {
                var source = FaceInputSource;
                return SupportsNativeFaceTracking && source.SupportsNativeFaceTracking &&
                    (source.ActiveFaceInput != null || source.PreviewFaceTracking);
            }
        }

        private const int FaceInputSize = 102;
        private const double FaceOscIdleSeconds = 2.0;

        [Serializable]
        public class FaceTrackingPreviewInput
        {
            public Key Key;
            [Range(0f, 1f)] public float Value;
        }

        [HideInInspector] public List<FaceTrackingPreviewInput> FaceTrackingPreviewInputs = new List<FaceTrackingPreviewInput>();
        private const int MaxFaceBlendSetEntries = 64;
        private FaceTrackingPreview facePreview;
        private byte[] faceOscPreview;
        private double lastFaceOscPacket;
        private LyumaAv3Runtime FaceInputSource => AvatarSyncSource ? AvatarSyncSource : this;

        private byte[] ActiveFaceInput
        {
            get
            {
                if (!SupportsNativeFaceTracking)
                    return null;
                return UnityEditor.EditorApplication.timeSinceStartup - lastFaceOscPacket < FaceOscIdleSeconds ? faceOscPreview : null;
            }
        }

        internal bool ReadFaceTrackingPreviewValues(float[] values)
        {
            var packet = ActiveFaceInput;
            ReadFaceTrackingInputs(values, PreviewFaceTracking ? FaceTrackingPreviewInputs : null, packet, true);
            return packet != null;
        }

        public void ResetFaceTrackingPreviewInputs()
        {
            FaceTrackingPreviewInputs?.Clear();
            PreviewFaceTracking = false;
        }

        public void SetFaceTrackingPreviewInput(Key key, float value)
        {
            if (ActiveFaceInput != null || (uint)key >= (uint)Key.Max || float.IsNaN(value) || float.IsInfinity(value))
                return;
            PreviewFaceTracking = true;
            if (FaceTrackingPreviewInputs == null)
                FaceTrackingPreviewInputs = new List<FaceTrackingPreviewInput>();
            foreach (var sample in FaceTrackingPreviewInputs)
            {
                if (sample != null && sample.Key == key)
                {
                    sample.Value = Mathf.Clamp01(value);
                    return;
                }
            }
            FaceTrackingPreviewInputs.Add(new FaceTrackingPreviewInput {Key = key, Value = Mathf.Clamp01(value)});
        }

        private void RestoreFaceTrackingPreview() => facePreview?.Restore();

        private static void ApplyFaceBlendSetState(FaceSetBehaviour behaviour, Animator animator)
        {
            if (!animator || !animatorToTopLevelRuntime.TryGetValue(animator, out var runtime) || !runtime ||
                runtime.IsMirrorClone || runtime.IsShadowClone || runtime.isResetting || runtime.ResetAndHold ||
                !runtime.avadesc || !runtime.avadesc.enableFaceTracking || behaviour.blendSets == null)
                return;

            if (runtime.facePreview == null)
                runtime.facePreview = new FaceTrackingPreview(runtime.avadesc);

            int count = Math.Min(behaviour.blendSets.Count, MaxFaceBlendSetEntries);
            for (int i = 0; i < count; i++)
            {
                var entry = behaviour.blendSets[i];
                if (entry != null && runtime.TryResolveFaceSetWeight(entry, out float weight))
                    runtime.facePreview.SetWeight(entry.blendshapesSetName, weight, entry.lerpSpeed);
            }
        }

        private bool TryResolveFaceSetWeight(FaceSetBehaviour.BlendSet entry, out float weight)
        {
            weight = entry.weight;
            if (entry.type == FaceSetBehaviour.SourceType.Value)
                return true;
            if (entry.type != FaceSetBehaviour.SourceType.Parameter || !TryReadFaceWeightParameter(entry.sourceParameter, out weight))
                return false;
            if (entry.convertRange)
            {
                float amount = Mathf.InverseLerp(entry.sourceMin, entry.sourceMax, weight);
                weight = Mathf.Lerp(Mathf.Clamp01(entry.destMin), Mathf.Clamp01(entry.destMax), amount);
            }
            return true;
        }

        private bool TryReadFaceWeightParameter(string name, out float value)
        {
            if (name == "AvatarVersion")
            {
                value = AvatarVersion;
                return true;
            }
            foreach (var builtin in BUILTIN_PARAMETERS)
            {
                if (builtin.name != name)
                    continue;
                switch (builtin.valueGetter(this))
                {
                    case float number:
                        value = number;
                        return true;
                    case int integer:
                        value = integer;
                        return true;
                    case bool flag:
                        value = flag ? 1f : 0f;
                        return true;
                }
            }
            if (name != null && FloatToIndex.TryGetValue(name, out int floatIndex))
                value = Floats[floatIndex].value;
            else if (name != null && IntToIndex.TryGetValue(name, out int intIndex))
                value = Ints[intIndex].value;
            else if (name != null && BoolToIndex.TryGetValue(name, out int boolIndex))
                value = Bools[boolIndex].value ? 1f : 0f;
            else
            {
                value = 0f;
                return false;
            }
            return true;
        }

        private const string FullFaceTrackingAddress = "/avatar/avatarfullfacetracking";
        private const string UserEyeTrackingAddress = "/avatar/parameters/UserEyeTracking";
        private const string UserFaceTrackingAddress = "/avatar/parameters/UserFaceTracking";

        private static bool IsFaceTrackingStatusAddress(string address) =>
            address == FullFaceTrackingAddress || address == UserEyeTrackingAddress || address == UserFaceTrackingAddress;

        private void AddFaceTrackingOscStatus(List<A3ESimpleOSC.OSCMessage> messages)
        {
            Add(FullFaceTrackingAddress, SupportsNativeFaceTracking);
            Add(UserEyeTrackingAddress, UserEyeTracking);
            Add(UserFaceTrackingAddress, UserFaceTracking);

            void Add(string address, bool value)
            {
                messages.Add(new A3ESimpleOSC.OSCMessage {
                    path = address, arguments = new object[] {value}, time = new Vector2Int(-1, -1)
                });
            }
        }

        private void ReadFaceTrackingOscPreview(object[] arguments)
        {
            if (!SupportsNativeFaceTracking || arguments == null
                || arguments.Length != 1 || !(arguments[0] is byte[] bytes) || bytes.Length != FaceInputSize)
                return;
            faceOscPreview = (byte[])bytes.Clone();
            lastFaceOscPacket = UnityEditor.EditorApplication.timeSinceStartup;
        }

        private void OnDisable()
        {
            RestoreFaceTrackingPreview();
            faceOscPreview = null;
        }

        private void ApplyFaceForwarding()
        {
            if (!avadesc || !avadesc.enableFaceTracking || (avadesc.faceTrackingParameterBehaviors?.Count ?? 0) == 0 ||
                IsMirrorClone || IsShadowClone)
                return;

            if (facePreview == null)
                facePreview = new FaceTrackingPreview(avadesc);
            if (!facePreview.HasForwarding)
                return;

            var source = FaceInputSource;
            bool active = UserFaceTracking;
            var packet = active ? source.ActiveFaceInput : null;
            var manual = active && packet == null ? source.FaceTrackingPreviewInputs : null;
            facePreview.ReadInputWeights(manual, packet, active);
            // Forwarding rules also run with zero input when a tracker disconnects.
            facePreview.ForwardToAnimator(this, avadesc.useAllTrackingKeys);
        }

        private void ApplyFaceTrackingPreview()
        {
            if (!UserFaceTracking || ResetAndHold || isResetting || IsMirrorClone || IsShadowClone)
                return;

            var source = FaceInputSource;
            var packet = source.ActiveFaceInput;
            if (facePreview == null)
                facePreview = new FaceTrackingPreview(avadesc);
            facePreview.Apply(source.FaceTrackingPreviewInputs, packet);
        }

        private void CopyFaceTrackingPreview(SkinnedMeshRenderer renderer, SkinnedMeshRenderer shadow, SkinnedMeshRenderer mirror)
        {
            if (facePreview == null)
                return;
            facePreview.CopyDrivenShapes(renderer, shadow);
            facePreview.CopyDrivenShapes(renderer, mirror);
        }

        private static void ReadFaceTrackingInputs(float[] values, List<FaceTrackingPreviewInput> samples, byte[] oscBytes, bool includeAllKeys)
        {
            Array.Clear(values, 0, values.Length);
            if (oscBytes != null)
            {
                for (int index = 0; index < Math.Min(oscBytes.Length, values.Length); index++)
                    if (includeAllKeys || Descriptor.IsBasicFaceTrackingKey(index))
                        values[index] = oscBytes[index] / 255f;
            }
            else if (samples != null)
            {
                foreach (var sample in samples)
                {
                    if (sample != null && (uint)sample.Key < (uint)values.Length
                        && !float.IsNaN(sample.Value) && !float.IsInfinity(sample.Value)
                        && (includeAllKeys || Descriptor.IsBasicFaceTrackingKey((int)sample.Key)))
                        values[(int)sample.Key] = Mathf.Clamp01(sample.Value);
                }
            }
        }

        private sealed class FaceTrackingPreview
        {
            private sealed class SetState
            {
                private readonly FaceSet authored;
                private BlendingState blend;
                public string Name => authored.setName;
                public float Weight => blend == null ? Mathf.Clamp01(authored.setWeight) : blend.UpdateBlending();
                public float FrameWeight;

                public SetState(FaceSet authored) => this.authored = authored;

                public void SetWeight(float weight, float speed)
                {
                    float start = Weight;
                    weight = Mathf.Clamp01(weight);
                    speed = Mathf.Clamp(speed, 0f, 100f);
                    if (blend == null)
                        blend = new BlendingState();
                    blend.StartBlend(start, weight, speed > 0f ? Mathf.Abs(weight - start) / speed : 0f);
                }
            }

            private sealed class Shape
            {
                public SkinnedMeshRenderer Renderer;
                public Mesh Mesh;
                public int Index;
                public float Original;
                public float Strength;
                public bool Driven;
                public bool WasDriven;
                public bool IsValid => Renderer && Renderer.sharedMesh == Mesh;

                public void BeginDrive()
                {
                    if (Driven)
                        return;
                    Original = Renderer.GetBlendShapeWeight(Index);
                    Driven = true;
                    Strength = 0;
                }
            }

            private struct Mapping
            {
                public Shape Shape;
                public int KeyIndex;
                public float Multiplier;
                public SetState Set;
            }

            private readonly List<SetState> sets = new List<SetState>();
            private readonly Dictionary<string, SetState> namedSets = new Dictionary<string, SetState>(StringComparer.Ordinal);
            private readonly List<Shape> shapes = new List<Shape>();
            private readonly List<Mapping> mappings = new List<Mapping>();
            private readonly List<(Descriptor.FaceTrackingParameterBehavior rule, List<Shape> targets)> directBehaviors =
                new List<(Descriptor.FaceTrackingParameterBehavior, List<Shape>)>();
            private readonly List<(Descriptor.FaceTrackingParameterBehavior rule, List<Shape> targets)> shapeLimits =
                new List<(Descriptor.FaceTrackingParameterBehavior, List<Shape>)>();
            private readonly List<Descriptor.FaceTrackingParameterBehavior> forwarded = new List<Descriptor.FaceTrackingParameterBehavior>();
            private readonly List<(Descriptor.FaceTrackingParameterBehavior rule, SetState set)> continuousSetWeights =
                new List<(Descriptor.FaceTrackingParameterBehavior, SetState)>();
            private readonly float[] inputWeights = new float[(int)Key.Max];
            public bool HasForwarding => forwarded.Count != 0;

            public FaceTrackingPreview(VRC.SDK3.Avatars.Components.VRCAvatarDescriptor descriptor)
            {
                var byName = new Dictionary<string, List<Shape>>(StringComparer.Ordinal);
                var seen = new HashSet<SkinnedMeshRenderer>();
                IEnumerable<SkinnedMeshRenderer> renderers = descriptor.faceTrackingMeshes;
                foreach (var renderer in renderers ?? Array.Empty<SkinnedMeshRenderer>())
                {
                    if (!renderer || !renderer.sharedMesh || !seen.Add(renderer))
                        continue;
                    for (int index = 0; index < renderer.sharedMesh.blendShapeCount; index++)
                    {
                        string name = renderer.sharedMesh.GetBlendShapeName(index);
                        if (!byName.TryGetValue(name, out var targets))
                        {
                            targets = new List<Shape>();
                            byName.Add(name, targets);
                        }
                        targets.Add(new Shape {Renderer = renderer, Mesh = renderer.sharedMesh, Index = index});
                    }
                }
                var mapped = new HashSet<Shape>();
                IEnumerable<FaceSet> authoredSets = descriptor.faceTrackingBlendshapesSetList;
                foreach (var set in authoredSets ?? Array.Empty<FaceSet>())
                {
                    if (set?.faceTrackingBlendshapeNames == null)
                        continue;
                    var state = new SetState(set);
                    sets.Add(state);
                    if (!string.IsNullOrEmpty(state.Name) && !namedSets.ContainsKey(state.Name))
                        namedSets.Add(state.Name, state);
                    int count = Math.Min(set.faceTrackingBlendshapeNames.Length, (int)Key.Max);
                    for (int key = 0; key < count; key++)
                    {
                        string name = set.faceTrackingBlendshapeNames[key];
                        if (string.IsNullOrEmpty(name) || !byName.TryGetValue(name, out var targets))
                            continue;
                        float multiplier = set.faceTrackingBlendshapeMultipliers != null
                            && key < set.faceTrackingBlendshapeMultipliers.Length
                            ? set.faceTrackingBlendshapeMultipliers[key] : 1f;
                        foreach (var target in targets)
                        {
                            if (mapped.Add(target))
                                shapes.Add(target);
                            mappings.Add(new Mapping
                            {
                                Shape = target, KeyIndex = key, Multiplier = multiplier, Set = state
                            });
                        }
                    }
                }
                if (descriptor.faceTrackingParameterBehaviors == null)
                    return;
                foreach (var behavior in descriptor.faceTrackingParameterBehaviors)
                {
                    if (behavior == null || behavior.combineMode == Descriptor.ParameterBehaviorCombineMode.Custom)
                        continue;
                    if (behavior.targetMode == Descriptor.ParameterBehaviorTargetMode.ForwardToAnimator)
                    {
                        if (!string.IsNullOrEmpty(behavior.outputParameterName))
                            forwarded.Add(behavior);
                        continue;
                    }
                    if (behavior.targetMode == Descriptor.ParameterBehaviorTargetMode.ApplyBlendSetWeight)
                    {
                        if (!string.IsNullOrEmpty(behavior.targetBlendSetName) &&
                            namedSets.TryGetValue(behavior.targetBlendSetName, out var set))
                            continuousSetWeights.Add((behavior, set));
                        continue;
                    }
                    if (string.IsNullOrEmpty(behavior.targetBlendshapeName) ||
                        !byName.TryGetValue(behavior.targetBlendshapeName, out var targets))
                        continue;
                    switch (behavior.targetMode)
                    {
                        case Descriptor.ParameterBehaviorTargetMode.ApplyToBlendshape:
                            directBehaviors.Add((behavior, targets));
                            break;
                        case Descriptor.ParameterBehaviorTargetMode.LimitBlendshapeMin:
                        case Descriptor.ParameterBehaviorTargetMode.LimitBlendshapeMax:
                            shapeLimits.Add((behavior, targets));
                            break;
                        default:
                            continue;
                    }
                    foreach (var target in targets)
                        if (mapped.Add(target))
                            shapes.Add(target);
                }
            }

            public void SetWeight(string name, float weight, float speed)
            {
                if (!string.IsNullOrEmpty(name) && !float.IsNaN(weight) && !float.IsInfinity(weight) &&
                    !float.IsNaN(speed) && !float.IsInfinity(speed) && namedSets.TryGetValue(name, out var set))
                    set.SetWeight(weight, speed);
            }

            public void ReadInputWeights(List<FaceTrackingPreviewInput> samples, byte[] oscBytes, bool includeAllKeys) =>
                ReadFaceTrackingInputs(inputWeights, samples, oscBytes, includeAllKeys);

            public void ForwardToAnimator(LyumaAv3Runtime runtime, bool allKeys)
            {
                foreach (var rule in forwarded)
                {
                    if (!runtime.FloatToIndex.TryGetValue(rule.outputParameterName, out int index) ||
                        !TryCombine(rule, allKeys, out float value))
                        continue;
                    runtime.Floats[index].exportedValue = value;
                }
            }

            public void Apply(List<FaceTrackingPreviewInput> samples, byte[] oscBytes)
            {
                ReadInputWeights(samples, oscBytes, true);
                foreach (var set in sets)
                    set.FrameWeight = set.Weight;
                foreach (var (rule, set) in continuousSetWeights)
                    if (TryCombine(rule, true, out float weight))
                        set.FrameWeight = weight;

                foreach (var mapping in mappings)
                {
                    float setWeight = mapping.Set.FrameWeight;
                    if (!(setWeight > 0) || !mapping.Shape.IsValid)
                        continue;
                    var shape = mapping.Shape;
                    shape.BeginDrive();
                    float weight = inputWeights[mapping.KeyIndex] * mapping.Multiplier * setWeight;
                    if (!float.IsNaN(weight))
                        shape.Strength = Mathf.Max(shape.Strength, Mathf.Clamp01(weight));
                }
                ApplyShapeBehaviors(directBehaviors);
                ApplyShapeBehaviors(shapeLimits);
                foreach (var shape in shapes)
                {
                    if (shape.Driven)
                        shape.Renderer.SetBlendShapeWeight(shape.Index, shape.Strength * 100f);
                }
            }

            private void ApplyShapeBehaviors(List<(Descriptor.FaceTrackingParameterBehavior rule, List<Shape> targets)> behaviors)
            {
                foreach (var (rule, targets) in behaviors)
                {
                    if (!TryCombine(rule, true, out float value))
                        continue;
                    if (!string.IsNullOrEmpty(rule.weightBlendSetName))
                    {
                        if (!namedSets.TryGetValue(rule.weightBlendSetName, out var set) || !(set.FrameWeight > 0))
                            continue;
                        value *= set.FrameWeight;
                    }
                    foreach (var shape in targets)
                    {
                        if (!shape.IsValid)
                            continue;
                        if (!shape.Driven)
                        {
                            shape.BeginDrive();
                            shape.Strength = Mathf.Clamp01(shape.Original / 100f);
                        }
                        switch (rule.targetMode)
                        {
                            case Descriptor.ParameterBehaviorTargetMode.LimitBlendshapeMin:
                                shape.Strength = Mathf.Max(shape.Strength, value);
                                break;
                            case Descriptor.ParameterBehaviorTargetMode.LimitBlendshapeMax:
                                shape.Strength = Mathf.Min(shape.Strength, value);
                                break;
                            default:
                                shape.Strength = value;
                                break;
                        }
                    }
                }
            }

            private bool TryCombine(Descriptor.FaceTrackingParameterBehavior rule, bool allKeys, out float value)
            {
                var combine = rule.combineMode;
                value = combine == Descriptor.ParameterBehaviorCombineMode.Min ||
                    combine == Descriptor.ParameterBehaviorCombineMode.Multiply ? 1f : 0f;
                var keys = rule.inputTrackingKeys;
                if (keys == null || keys.Length == 0)
                    return false;
                for (int index = 0; index < keys.Length; index++)
                {
                    int key = keys[index];
                    if ((uint)key >= (uint)inputWeights.Length ||
                        !(allKeys || Descriptor.IsBasicFaceTrackingKey(key)))
                        return false;
                    float input = inputWeights[key];
                    if (rule.inputInverted != null && index < rule.inputInverted.Length && rule.inputInverted[index])
                        input = 1f - input;
                    switch (combine)
                    {
                        case Descriptor.ParameterBehaviorCombineMode.Min: value = Mathf.Min(value, input); break;
                        case Descriptor.ParameterBehaviorCombineMode.Max: value = Mathf.Max(value, input); break;
                        case Descriptor.ParameterBehaviorCombineMode.Add: value += input; break;
                        case Descriptor.ParameterBehaviorCombineMode.Multiply: value *= input; break;
                        default: return false;
                    }
                }
                value = Mathf.Clamp01(value);
                return true;
            }

            public void CopyDrivenShapes(SkinnedMeshRenderer source, SkinnedMeshRenderer target)
            {
                if (!target || target.sharedMesh != source.sharedMesh)
                    return;
                foreach (var shape in shapes)
                    if ((shape.Driven || shape.WasDriven) && shape.IsValid && shape.Renderer == source)
                        target.SetBlendShapeWeight(shape.Index, source.GetBlendShapeWeight(shape.Index));
            }

            public void Restore()
            {
                foreach (var shape in shapes)
                {
                    shape.WasDriven = shape.Driven;
                    if (!shape.Driven)
                        continue;
                    if (shape.IsValid)
                        shape.Renderer.SetBlendShapeWeight(shape.Index, shape.Original);
                    shape.Driven = false;
                }
            }
        }
    }
}
#endif
