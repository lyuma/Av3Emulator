/* Copyright (c) 2020-2022 Lyuma <xn.lyuma@gmail.com>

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
# if VRC_SDK_VRCSDK3 // (legacy?) Gesture Manager wraps with VRC_SDK_VRCSDK3
# if GESTURE_MANAGER 
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BlackStartX.GestureManager.Editor.Modules.Vrc3;
using BlackStartX.GestureManager.Editor.Modules.Vrc3.Params;
using BlackStartX.GestureManager.Editor.Modules.Vrc3.RadialSlices;
using Lyuma.Av3Emulator.Runtime;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using static VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control;

namespace Lyuma.Av3Emulator.Editor.GestureManagerBridge
{
	[CustomEditor(typeof(GestureManagerAv3Menu))]
	public class GestureManagerAv3MenuEditor : LyumaAv3MenuEditor
	{
		private readonly Dictionary<Texture2D, Texture2D> _resizedIcons = new Dictionary<Texture2D, Texture2D>();

		class StubAv3Module : ModuleVrc3 {
			class VelocityParam : Vrc3Param {
				public LyumaAv3Runtime runtime;
				public int axis;
				public VelocityParam(string name, LyumaAv3Runtime runtime, int axis) : base(name, AnimatorControllerParameterType.Float) {
					this.axis = axis;
					this.runtime = runtime;
				}
#if GESTURE_MANAGER_3_8_9
				public override float FloatValue() {
#else
				public override float Get() {
#endif
					Vector3 vel = runtime.Velocity;
					return vel[axis];
				}
#if GESTURE_MANAGER_3_9_3
				protected override void InternalSet(float value, object ignored) {
#else
				protected override void InternalSet(float value) {
#endif
					Vector3 vel = runtime.Velocity;
					if (axis == 3) {
						vel = vel.normalized * value;
					} else {
						vel[axis] = value;
					}
					runtime.Velocity = vel;
				}
			}
			class EyeHeightMetersParam : Vrc3Param {
				public LyumaAv3Runtime runtime;
				public StubAv3Module module;
				public EyeHeightMetersParam(string name, LyumaAv3Runtime runtime, StubAv3Module module) : base(name, AnimatorControllerParameterType.Float) {
					this.runtime = runtime;
					this.module = module;
				}
#if GESTURE_MANAGER_3_8_9
				public override float FloatValue() {
#else
				public override float Get() {
#endif
					return runtime.AvatarHeight;
				}
#if GESTURE_MANAGER_3_9_3
				protected override void InternalSet(float value, object ignored) {
#else
				protected override void InternalSet(float value) {
#endif
					if (value == 0.0f)
					{
						runtime.AvatarHeight = runtime.DefaultViewPosition.y;
						runtime.ResetAvatar = true;
						module._doReset = true;
						throw new Exception("Resetting avatar. Please ignore.");
					}
					runtime.AvatarHeight = (float)value;
				}
			}


			class BuiltinVrcParam : Vrc3Param {
				public LyumaAv3Runtime.BuiltinParameterDefinition parameter;
				public LyumaAv3Runtime runtime;
				public BuiltinVrcParam(string name, LyumaAv3Runtime runtime, LyumaAv3Runtime.BuiltinParameterDefinition parameter) : base(name,
					parameter.type == VRCExpressionParameters.ValueType.Bool ? AnimatorControllerParameterType.Bool :
						(parameter.type == VRCExpressionParameters.ValueType.Float ? AnimatorControllerParameterType.Float : AnimatorControllerParameterType.Int)) {
					this.parameter = parameter;
					this.runtime = runtime;
				}
#if GESTURE_MANAGER_3_8_9
				public override float FloatValue() {
#else
				public override float Get() {
#endif
					return Convert.ToSingle(this.parameter.valueGetter(runtime));
				}
#if GESTURE_MANAGER_3_9_3
				protected override void InternalSet(float value, object ignored) {
#else
				protected override void InternalSet(float value) {
#endif
					if (parameter.type == VRCExpressionParameters.ValueType.Bool) {
						this.parameter.valueSetter(runtime, value > 0.5f);
					} else if (parameter.type == VRCExpressionParameters.ValueType.Float) {
						this.parameter.valueSetter(runtime, value);
					} else if (parameter.type == VRCExpressionParameters.ValueType.Int) {
						this.parameter.valueSetter(runtime, (int)value);
					}
				}
			}
			class ReflectedVrcParam : Vrc3Param {
				public FieldInfo property;
				public LyumaAv3Runtime runtime;
				public ReflectedVrcParam(string name, LyumaAv3Runtime runtime, System.Reflection.FieldInfo property) : base(name,
					property.FieldType == typeof(bool) ? AnimatorControllerParameterType.Bool : (property.FieldType == typeof(float) ? AnimatorControllerParameterType.Float : AnimatorControllerParameterType.Int)) {
					this.property = property;
					this.runtime = runtime;
				}
#if GESTURE_MANAGER_3_8_9
				public override float FloatValue() {
#else
				public override float Get() {
#endif
					if (property.FieldType == typeof(bool)) {
						return ((bool)property.GetValue(runtime)) ? 1.0f : 0.0f;
					} else if (property.FieldType == typeof(float)) {
						return (float)property.GetValue(runtime);
					} else if (property.FieldType == typeof(int)) {
						return (int)property.GetValue(runtime);
					} else {
						return (float)(int)Convert.ChangeType(property.GetValue(runtime), typeof(int));
					}
				}
#if GESTURE_MANAGER_3_9_3
				protected override void InternalSet(float value, object ignored) {
#else
				protected override void InternalSet(float value) {
#endif
					// UnityEngine.Debug.Log("Internal set bool " + param.name + " to " + value + " was " + param.value + "(" + param.lastValue + ")");
					if (property.FieldType == typeof(bool)) {
						property.SetValue(runtime, value > 0.5f);
					} else if (property.FieldType == typeof(float)) {
						property.SetValue(runtime, value);
					} else if (property.FieldType == typeof(int)) {
						property.SetValue(runtime, (int)value);
					} else {
						property.SetValue(runtime, Convert.ChangeType((int)value, Enum.GetUnderlyingType(property.FieldType)));
					}
				}
			}
			class StubVrcBoolParam : Vrc3Param {
				public LyumaAv3Runtime.BoolParam param;
				public StubVrcBoolParam(string name, LyumaAv3Runtime.BoolParam param) : base(name, AnimatorControllerParameterType.Bool) { this.param = param; }
#if GESTURE_MANAGER_3_8_9
				public override float FloatValue() {
#else
				public override float Get() {
#endif
					return param.value ? 1.0f : 0.0f;
				}
#if GESTURE_MANAGER_3_9_3
				protected override void InternalSet(float value, object ignored) {
#else
				protected override void InternalSet(float value) {
#endif
					UnityEngine.Debug.Log("Internal set bool " + param.name + " to " + value + " was " + param.value + "(" + param.lastValue + ")");
					param.value = value > 0.5f ? true: false;
				}
			}
			class StubVrcIntParam : Vrc3Param {
				public LyumaAv3Runtime.IntParam param;
				public StubVrcIntParam(string name, LyumaAv3Runtime.IntParam param) : base(name, AnimatorControllerParameterType.Int) { this.param = param; }
#if GESTURE_MANAGER_3_8_9
				public override float FloatValue() {
#else
				public override float Get() {
#endif
					return param.value;
				}
				
#if GESTURE_MANAGER_3_9_3
				protected override void InternalSet(float value, object ignored) {
#else
				protected override void InternalSet(float value) {
#endif
					UnityEngine.Debug.Log("Internal set int " + param.name + " to " + value + " was " + param.value + "(" + param.lastValue + ")");
					param.value = (int)value;
				}
			}
			class StubVrcFloatParam : Vrc3Param {
				public LyumaAv3Runtime.FloatParam param;
				public StubVrcFloatParam(string name, LyumaAv3Runtime.FloatParam param) : base(name, AnimatorControllerParameterType.Float) { this.param = param; }
#if GESTURE_MANAGER_3_8_9
				public override float FloatValue() {
#else
				public override float Get() {
#endif
					return param.value;
				}
#if GESTURE_MANAGER_3_9_3
				protected override void InternalSet(float value, object ignored) {
#else
				protected override void InternalSet(float value) {
#endif
					param.value = value;
					param.exportedValue = value;
				}
			}
			public RadialSliceControl.RadialSettings heightSettings;
			public LyumaAv3Runtime _runtime;
			public bool _doReset;
			public StubAv3Module(LyumaAv3Runtime runtime, VRCAvatarDescriptor avatarDescriptor) : base(avatarDescriptor)
			{
				_runtime = runtime;
			}



			public override void Update()
			{
				// UnityEngine.Debug.Log("Updating " + Params.Keys);
				// if (_dummyMode != DummyMode.None && (!DummyAvatar || Avatar.activeSelf)) DisableDummy();
				// foreach (var weightController in _weightControllers) weightController.Update();
				foreach (var param in Params.Values) {
					if (param is StubVrcBoolParam) {
						StubVrcBoolParam bparam = (StubVrcBoolParam) param;
						if (bparam.param.lastValue != bparam.param.value) {
							bparam.Set(this, bparam.param.value ? 1.0f : 0.0f);
						}
					}
					if (param is StubVrcIntParam) {
						StubVrcIntParam iparam = (StubVrcIntParam) param;
						if (iparam.param.lastValue != iparam.param.value) {
							iparam.Set(this, iparam.param.value);
						}
					}
					if (param is StubVrcFloatParam) {
						StubVrcFloatParam fparam = (StubVrcFloatParam) param;
						if (fparam.param.lastValue != fparam.param.value) {
							fparam.Set(this, fparam.param.value);
						}
					}
				}
			}

			public Vrc3Param addReflectedParam(string builtinprop, string gestureProp) {
				var property = _runtime.GetType().GetField(builtinprop, BindingFlags.Instance | BindingFlags.Public | BindingFlags.Default);
				if (property == null) {
					UnityEngine.Debug.Log("Failed to find property " + builtinprop + " for " + _runtime);
				} else {
					Vrc3Param ret = new ReflectedVrcParam(gestureProp, _runtime, property);
					Params.Add(gestureProp, ret);
					return ret;
				}
				return null;
			}

			public Vrc3Param PoseIK, PoseT, HeadChop;
			public override void InitForAvatar()
			{
				if (Params.Count > 0) {
					_runtime.ResetAvatar = true;
					return;
				}
				Params.Clear();
				foreach (var builtinprop in LyumaAv3Runtime.BUILTIN_PARAMETERS) {
					if (builtinprop.name == "VelocityX") {
						Params.Add(builtinprop.name, new VelocityParam(builtinprop.name, _runtime, 0));
					} else if (builtinprop.name == "VelocityY") {
						Params.Add(builtinprop.name, new VelocityParam(builtinprop.name, _runtime, 1));
					} else if (builtinprop.name == "VelocityZ") {
						Params.Add(builtinprop.name, new VelocityParam(builtinprop.name, _runtime, 2));
					} else if (builtinprop.name == "VelocityMagnitude") {
						Params.Add(builtinprop.name, new VelocityParam(builtinprop.name, _runtime, 3));
					} else if (builtinprop.name == "EyeHeightAsMeters") {
						Params.Add(builtinprop.name, new EyeHeightMetersParam(builtinprop.name, _runtime, this));
					} else {
						Params.Add(builtinprop.name, new BuiltinVrcParam(builtinprop.name, _runtime, builtinprop));
					}
				}
				PoseIK = addReflectedParam("IKPoseCalibration", "PoseIK");
				PoseT = addReflectedParam("TPoseCalibration", "PoseT");
				HeadChop = addReflectedParam("EnableHeadScaling", "HeadChop");
				addReflectedParam("Jump", "Av3 Emu Jump");
				foreach (var xbool in _runtime.Bools) {
					if (LyumaAv3Runtime.BUILTIN_PARAMETERS.Any(x => x.name == xbool.name)) continue;
					if (Params.ContainsKey(xbool.name)) {
						UnityEngine.Debug.LogWarning("Duplicate parameter " + xbool.name);
					} else {
						Params.Add(xbool.name, new StubVrcBoolParam(xbool.name, xbool));
					}
				}
				foreach (var xint in _runtime.Ints) {
					if (LyumaAv3Runtime.BUILTIN_PARAMETERS.Any(x => x.name == xint.name)) continue;
					if (Params.ContainsKey(xint.name)) {
						UnityEngine.Debug.LogWarning("Duplicate parameter " + xint.name + " maybe with different type.");
					} else {
						Params.Add(xint.name, new StubVrcIntParam(xint.name, xint));
					}
				}
				foreach (var xfloat in _runtime.Floats) {
					if (LyumaAv3Runtime.BUILTIN_PARAMETERS.Any(x => x.name == xfloat.name)) continue;
					if (Params.ContainsKey(xfloat.name)) {
						UnityEngine.Debug.LogWarning("Duplicate parameter " + xfloat.name + " maybe with different type.");
					} else {
						Params.Add(xfloat.name, new StubVrcFloatParam(xfloat.name, xfloat));
					}
				}
				FieldInfo HeightSettings = typeof(ModuleVrc3).GetField("HeightSettings", BindingFlags.NonPublic | BindingFlags.Instance);
				if (HeightSettings != null)
				{
					heightSettings = RadialSliceControl.RadialSettings.Height(_runtime.DefaultViewPosition.y);
					HeightSettings.SetValue(this, heightSettings);
				}
			}

		}

		private class Av3RadialPage : RadialPage
		{
			private readonly IReadOnlyList<RadialSliceBase> _controls;
			private readonly VRCExpressionsMenu _menu;
			private readonly Av3RadialMenu _radialMenu;

			public Av3RadialPage(Av3RadialMenu radialMenu, VRCExpressionsMenu menu, Vrc3Param param, float value)
				: base(radialMenu, menu, param, value)
			{
				_radialMenu = radialMenu;
				_menu = menu;
			}

			public Av3RadialPage(Av3RadialMenu radialMenu, IReadOnlyList<RadialSliceBase> controls)
				: base(radialMenu, controls)
			{
				_radialMenu = radialMenu;
				_controls = controls;
			}

			internal void ReloadColors()
			{
				if (_controls == null) return;
				foreach (var slice in _controls) slice.ReloadColors();
			}

			public void Open()
			{
				if (_menu) _radialMenu.SetMenu(_menu);
				else _radialMenu.SetCustom(_controls);
			}
		}


		private class Av3RadialSliceControl : RadialSliceControl
		{
			private readonly Av3RadialMenu _menu;
			private readonly ControlType _type;
			private readonly Vrc3Param _parameter;
			private readonly Vrc3Param[] _subParameters;
			private readonly VRCExpressionsMenu _subMenu;
			private readonly VRCExpressionsMenu.Control.Label[] _subLabels;

			private static FieldInfo fieldActiveValue = typeof(RadialSliceDynamic).GetField("ActiveValue", BindingFlags.Instance | BindingFlags.NonPublic);
			private static FieldInfo fieldOffValue = typeof(RadialSliceDynamic).GetField("OffValue", BindingFlags.Instance | BindingFlags.NonPublic);
			private static FieldInfo fieldPressingButton = typeof(RadialMenu).GetField("PressingButton", BindingFlags.Instance | BindingFlags.NonPublic);
			private static MethodInfo methodAmplifiedValue = typeof(RadialSliceControl).GetMethod("AmplifiedValue", BindingFlags.Instance | BindingFlags.NonPublic);
			private static MethodInfo methodOpenPuppet = typeof(RadialMenu).GetMethod("OpenPuppet", BindingFlags.Instance | BindingFlags.NonPublic);

			internal void SetControlValue() => SetValue((float)fieldActiveValue.GetValue(this));

			internal void SetValue(float value) => _parameter?.Set(_menu._module, (float)methodAmplifiedValue.Invoke(this, new object[]{value}));

			internal void SetSubValue(int index, float value) => _subParameters[index]?.Set(_menu._module, (float)methodAmplifiedValue.Invoke(this, new object[]{value}));

			public Av3RadialSliceControl(Av3RadialMenu menu, VRCExpressionsMenu.Control control) : base(menu, control)
			{
				_menu = menu;
				_type = control.type;
				_subMenu = control.subMenu;
				_subLabels = control.labels;
				_parameter = menu.GetParam(control.parameter.name);
				_subParameters = control.subParameters == null ? Array.Empty<Vrc3Param>() : control.subParameters.Select(parameter => menu.GetParam(parameter.name)).ToArray();
			}


			public override void OnClickEnd()
			{
				try {
					switch (_type)
					{
						case ControlType.Button:
							if (fieldPressingButton.GetValue(_menu) == this) fieldPressingButton.SetValue(_menu, null);
							else return;
							SetValue(0);
							break;
						case ControlType.Toggle:
							if (RadialMenuUtility.Is(FloatValue(), (float)fieldActiveValue.GetValue(this))) SetValue((float)fieldOffValue.GetValue(this));
							else SetControlValue();
							break;
						case ControlType.SubMenu:
							if (!_subMenu) break;
							SetControlValue();
							_menu.OpenMenu(_subMenu, _parameter, (float)fieldActiveValue.GetValue(this));
							break;
						case ControlType.TwoAxisPuppet:
							methodOpenPuppet.Invoke(_menu, new object[]{new BlackStartX.GestureManager.Editor.Modules.Vrc3.RadialPuppets.TwoAxisPuppet(this)});
							break;
						case ControlType.FourAxisPuppet:
							methodOpenPuppet.Invoke(_menu, new object[]{new BlackStartX.GestureManager.Editor.Modules.Vrc3.RadialPuppets.FourAxisPuppet(this)});
							break;
						case ControlType.RadialPuppet:
							methodOpenPuppet.Invoke(_menu, new object[]{new BlackStartX.GestureManager.Editor.Modules.Vrc3.RadialPuppets.RadialPuppet(this)});
							break;
						default: return;
					}
				}
				catch (Exception e)
				{
					Debug.LogException(e);
					base.OnClickEnd();
				}
			}
		}

		private class Av3RadialMenu : RadialMenu
		{
			private List<RadialPage> _menuPath;
			private FieldInfo _radialDescription;
			internal StubAv3Module _module;
			VRCExpressionsMenu _menu;

			private static MethodInfo methodSetButtons = typeof(RadialMenu).GetMethod("SetButtons", BindingFlags.Instance | BindingFlags.NonPublic, null,
					new Type[]{typeof(RadialSliceBase[]), typeof(int)}, null);
			private static MethodInfo methodSetButtonsRad = typeof(RadialMenu).GetMethod("SetButtons", BindingFlags.Instance | BindingFlags.NonPublic, null,
					new Type[]{typeof(int), typeof(float), typeof(float), typeof(Action<int, float, float, float>)}, null);

			public Av3RadialMenu(StubAv3Module module, bool official) : base(module, official) {
				_module = module;
				_menuPath = (List<RadialPage>)typeof(RadialMenu).GetField("_menuPath", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(this);
				// _buttons = (RadialSliceBase[])typeof(RadialMenu).GetField("_buttons", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(this);
				_radialDescription?.SetValue(this, typeof(RadialMenu).GetField("_radialDescription", BindingFlags.Instance | BindingFlags.NonPublic));
			}

			public void SetAv3(VRCExpressionsMenu menu)
			{
				_menu = menu;
				MainMenuPrefab();
			}


			// CODE DUPLICATED FROM GestureManager
			// All of this needs to be replicated because it hardcodes `private void GoBack()`
			// and calls it from the submenus to set its own default top level menu.

			private void SetButtons(int count, int max, Func<int, RadialSliceBase> create) => SetButtons((from iInt in Enumerable.Range(0, Math.Min(count, max)) select create(iInt)).ToArray());

			private void SetButtons(RadialSliceBase[] buttons, int deSel = -1)
			{
				methodSetButtons?.Invoke(this, new object[]{buttons, deSel});
			}

			private void SetButtons(int len, Action<int, float, float, float> create) => SetButtons(len, Mathf.Rad2Deg, Mathf.PI, create);

			private void SetButtons(int len, float radCurrent, float piCurrent, Action<int, float, float, float> create)
			{
				methodSetButtonsRad?.Invoke(this, new object[]{len, radCurrent, piCurrent, create});
			}

			/* ╭────────────────────────────╮ *
			*  │        Menu Prefabs        │ *
			*  ╰────────────────────────────╯ */

			internal void MainMenuPrefab()
			{
				_menuPath.Clear();
				var buttons = new RadialSliceBase[3];
				buttons[0] = new RadialSliceButton(OptionMainMenuPrefab, "Options", GetModuleVrc3Style("Option"));
				buttons[1] = new RadialSliceButton(ExpressionsMenu, "Expressions", GetModuleVrc3Style("Expressions"), enabled: true);
				buttons[2] = new RadialSliceButton(ClonesMenuPrefab, "Clones", GetModuleVrc3Style("Clones"), enabled: true);
				SetButtons(buttons);
			}

			private void ClonesMenuPrefab()
			{
				OpenCustom(new RadialSliceBase[]
				{
					new RadialSliceButton(AddNewRemote, "New Remote", GetModuleVrc3Style("SpawnRemoteUser")),
					new RadialSliceButton(AddNewFriend, "New Friend", GetModuleVrc3Style("SpawnRemoteFriend"))
				});
				// _radialMenuGui = Module.CloneGui;
			}

			private void AddNewRemote() {
				if (_module._runtime.emulator != null)
				{
					_module._runtime.emulator.ClonesAreOnFriendsList = false;
				}
				_module._runtime.CreateNonLocalClone = true;
			}

			private void AddNewFriend() {
				if (_module._runtime.emulator != null)
				{
					_module._runtime.emulator.ClonesAreOnFriendsList = true;
				}
				_module._runtime.CreateNonLocalClone = true;
			}

			private void LooksMenuPrefab()
			{
				OpenCustom(new RadialSliceBase[]
				{
					new RadialSliceButton(MainColorMenu, "Main", GetModuleVrc3Style("CustomColorMain")),
					new RadialSliceButton(BorderColorMenu, "Border", GetModuleVrc3Style("CustomColorBorder")),
					new RadialSliceButton(SelectedColorMenu, "Selected", GetModuleVrc3Style("CustomColorSelected"))
				});
			}

			private void MainColorMenu() => CustomColorMenu(RadialMenuUtility.Colors.Custom.Main);

			private void BorderColorMenu() => CustomColorMenu(RadialMenuUtility.Colors.Custom.Border);

			private void SelectedColorMenu() => CustomColorMenu(RadialMenuUtility.Colors.Custom.Selected);

			private Texture2D GetModuleVrc3Style(string name)
			{
				return (Texture2D)typeof(ModuleVrc3Styles).GetProperty(name, BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);
			}

			private void CustomColorMenu(RadialMenuUtility.Colors.CustomColor color)
			{
				OpenCustom(new[]
				{
					RadialMenuUtility.Buttons.RadialFromParam(this, "Hue", color.Hue, GetModuleVrc3Style("HuePicker")),
					RadialMenuUtility.Buttons.RadialFromParam(this, "Saturation", color.Sat, GetModuleVrc3Style("SaturationPicker")),
					RadialMenuUtility.Buttons.RadialFromParam(this, "Value", color.Val, GetModuleVrc3Style("ValuePicker"))
				});
				_radialDescription?.SetValue(this, new RadialDescription("Don't like the new color? ", "Reset it to default", "!", _ => color.Color = color.Reset));
			}

			private void OptionMainMenuPrefab()
			{
				OpenCustom(new RadialSliceBase[]
				{
					new RadialSliceButton(OptionExtraMenuPrefab, "Extra", GetModuleVrc3Style("Extras")),
					new RadialSliceButton(OptionTrackingMenuPrefab, "Tracking", GetModuleVrc3Style("HeadHands")),
					// new RadialSliceButton(Module.EnableEditMode, "Edit-Mode", GetModuleVrc3Style("Default")),
					new RadialSliceButton(LooksMenuPrefab, "Looks", GetModuleVrc3Style("Looks")),
					new RadialSliceButton(SupporterMenuPrefab, "Thanks to...", GetModuleVrc3Style("Emojis")),

					new RadialSliceButton(OptionStatesMenuPrefab, "States", GetModuleVrc3Style("Afk")),
					new RadialSliceButton(OptionLocomotionMenuPrefab, "Locomotion", GetModuleVrc3Style("Velocity")),
				});
			}

			private void OptionLocomotionMenuPrefab()
			{
				OpenCustom(new[]
				{
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Grounded", GetParam("Grounded"), GetModuleVrc3Style("Grounded")),
					RadialMenuUtility.Buttons.RadialFromParam(this, "Falling Speed", GetParam("VelocityY"), GetModuleVrc3Style("FallingSpeed"), amplify: -22f),
					RadialMenuUtility.Buttons.RadialFromParam(this, "Upright", GetParam("Upright"), GetModuleVrc3Style("Upright")),
					RadialMenuUtility.Buttons.AxisFromParams(this, "Velocity", GetParam("VelocityX"), GetParam("VelocityZ"), GetModuleVrc3Style("Velocity"), amplify: 7f)
				});
			}

			private void OptionTrackingMenuPrefab()
			{
				var param = GetParam("TrackingType");
				OpenCustom(new RadialSliceBase[]
				{
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Uninitialized", param, GetModuleVrc3Style("Uninitialized"), activeValue: 0f),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Generic", param, GetModuleVrc3Style("Generic"), activeValue: 1f),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Hands-only", param, GetModuleVrc3Style("HandsOnly"), activeValue: 2f),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "VRMode", GetParam("VRMode"), GetModuleVrc3Style("VRMode")),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Head And Hands", param, GetModuleVrc3Style("HeadHands"), activeValue: 3f),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "4-Point VR", param, GetModuleVrc3Style("FourPoint"), activeValue: 4f),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Full Body", param, GetModuleVrc3Style("FullBody"), activeValue: 6f)
				});
				_radialDescription?.SetValue(this, new RadialDescription("If you don't know what those are you can check the ", "documentation!", "", Application.OpenURL,
					"https://creators.vrchat.com/avatars/animator-parameters/#trackingtype-parameter"));
			}

			private void OptionStatesMenuPrefab()
			{
				OpenCustom(new[]
				{
					RadialMenuUtility.Buttons.ToggleFromParam(this, "T Pose", _module.PoseT, GetModuleVrc3Style("PoseT")),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Head Chops", _module.HeadChop, GetModuleVrc3Style("HeadChops")),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "AFK", GetParam("Afk"), GetModuleVrc3Style("Afk")),
					RadialMenuUtility.Buttons.RadialFromParam(this, "Vise", GetParam("Vise"), GetModuleVrc3Style("Visemes"), amplify: _module._runtime.avadesc.lipSync == VRC.SDKBase.VRC_AvatarDescriptor.LipSyncStyle.VisemeBlendShape ? 14 : 100),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Seated", GetParam("Seated"), GetModuleVrc3Style("Seated")),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Avatar Culling", GetParam("IsAnimatorEnabled"), GetModuleVrc3Style("IsAnimatorEnabled"), offValue: 1f, activeValue: 0f),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "IK Pose", _module.PoseIK, GetModuleVrc3Style("PoseIK"))
				});
			}

			private void OptionExtraMenuPrefab()
			{
				OpenCustom(new[]
				{
					RadialMenuUtility.Buttons.ToggleFromParam(this, "IsLocal", GetParam("IsLocal"), GetModuleVrc3Style("IsLocal")),
					RadialMenuUtility.Buttons.RadialFromParam(this, "Gesture\nRight Weight", GetParam("GestureRightWeight"), GetModuleVrc3Style("GestureRightWeight")),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "MuteSelf", GetParam("MuteSelf"), GetModuleVrc3Style("MuteSelf")),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "InStation", GetParam("InStation"), GetModuleVrc3Style("Seated")),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "Earmuffs", GetParam("Earmuffs"), GetModuleVrc3Style("Earmuffs")),
					RadialMenuUtility.Buttons.RadialFromParam(this, "Gesture\nLeft Weight", GetParam("GestureLeftWeight"), GetModuleVrc3Style("GestureLeftWeight")),
					RadialMenuUtility.Buttons.ToggleFromParam(this, "IsOnFriendsList", GetParam("IsOnFriendsList"), GetModuleVrc3Style("IsOnFriendsList"))
				});
			}

			private void QuickActionsMenuPrefab()
			{
				OpenCustom(new[]
				{
					new RadialSliceButton(_module.ResetAvatar, "Reset Avatar", GetModuleVrc3Style("Reset")),
					// new RadialSliceButton(Module.ResetPoses, "Release Poses", GetModuleVrc3Style("ReleasePoses")),
					new RadialSliceButton(_module.ResetHeight, "Reset Height", GetParam("ScaleModified"), GetModuleVrc3Style("ResetHeight")),
					RadialMenuUtility.Buttons.RadialFromParam(this, "Avatar Height", GetParam("EyeHeightAsMeters"), GetModuleVrc3Style("AvatarHeight"), settings: _module.heightSettings)
				});
			}

			private void SupporterMenuPrefab()
			{
				Vrc3Supporter.Check();
				OpenCustom(new RadialSliceBase[]
				{
					new RadialSliceSupporter(true, 0, 3, 400, GetModuleVrc3Style("SupportLike")),
					new RadialSliceSupporter(true, 1, 3, 800, GetModuleVrc3Style("SupportLike")),
					new RadialSliceSupporter(true, 2, 3, 1200, GetModuleVrc3Style("SupportLike")),
					new RadialSliceButton(null, "You!", GetModuleVrc3Style("SupportHeart")) { SelectedCenterColor = Color.red },
					new RadialSliceSupporter(false, 0, 3, 1600, GetModuleVrc3Style("SupportGold")),
					new RadialSliceSupporter(false, 1, 3, 2000, GetModuleVrc3Style("SupportGold")),
					new RadialSliceSupporter(false, 2, 3, 2400, GetModuleVrc3Style("SupportGold"))
				});
			}

			private void ExpressionsMenu()
			{
				if (_menu) OpenMenu(_menu, null, 0f);
				else QuickActionsMenuPrefab();
			}

			/* ╭────────────────────────────╮ *
			*  │            Menu            │ *
			*  ╰────────────────────────────╯ */

			internal void OpenMenu(VRCExpressionsMenu menu, Vrc3Param param, float value)
			{
				_menuPath.Add(new Av3RadialPage(this, menu, param, value));
				SetMenu(menu);
			}

			internal void SetMenu(VRCExpressionsMenu menu)
			{
				var isMain = menu == _menu;
				var defaultButtonsInt = isMain ? 2 : 1;
				var intCount = menu.controls.Count + defaultButtonsInt;
				var intMax = defaultButtonsInt + 8;

				SetButtons(intCount, intMax, intCurrent => intCurrent switch
				{
					0 => new RadialSliceButton(GoBack, "Back", isMain ? GetModuleVrc3Style("BackHome") : GetModuleVrc3Style("Back")),
					1 when isMain => new RadialSliceButton(QuickActionsMenuPrefab, "Quick Actions", GetModuleVrc3Style("Gear")),
					_ => new Av3RadialSliceControl(this, menu.controls[intCurrent - defaultButtonsInt])
				});
			}

			/* ╭────────────────────────────╮ *
			*  │        Custom Menus        │ *
			*  ╰────────────────────────────╯ */

			private void OpenCustom(IReadOnlyList<RadialSliceBase> controls)
			{
				_menuPath.Add(new Av3RadialPage(this, controls));
				SetCustom(controls);
			}

			internal void SetCustom(IReadOnlyList<RadialSliceBase> controls)
			{
				var isMain = _menuPath.Count == 1;
				SetButtons(controls.Count + 1, 10, i => i switch
				{
					0 => new RadialSliceButton(GoBack, "Back", isMain ? GetModuleVrc3Style("BackHome") : GetModuleVrc3Style("Back")),
					_ => controls[i - 1]
				});
			}

			/* ╭────────────────────────────╮ *
			*  │        Menu Actions        │ *
			*  ╰────────────────────────────╯ */

			private void GoBack()
			{
				RemoveMenu(_menuPath.Count - 1);
				if (_menuPath.Count == 0) MainMenuPrefab();
				else ((Av3RadialPage)_menuPath[^1]).Open();
			}

			private void RemoveMenu(int index)
			{
				var param = _menuPath[index].Param;
				_menuPath.RemoveAt(index);
				param?.Set(_module, 0);
			}


		}
		public override bool RequiresConstantRepaint() => false; //Manager.Module?.RequiresConstantRepaint ?? false;

		private VisualElement _root;
		private RadialMenu menu;

		private const int AntiAliasing = 4;


		StubAv3Module av3Module
		{
			get => (StubAv3Module)((GestureManagerAv3Menu)TargetMenu)._av3Module;
			set => ((GestureManagerAv3Menu)TargetMenu)._av3Module = value;
		}
		RadialMenu cachedMenu
		{
			get => (RadialMenu)((GestureManagerAv3Menu)TargetMenu)._cachedMenu;
			set => ((GestureManagerAv3Menu)TargetMenu)._cachedMenu = value;
		}

		private static FieldInfo fieldRadialMenus = typeof(ModuleVrc3).GetField("_radialMenus", BindingFlags.Instance | BindingFlags.NonPublic);
		private Dictionary<ScriptableObject, RadialMenu> RadialMenus => (Dictionary<ScriptableObject, RadialMenu>)fieldRadialMenus?.GetValue(av3Module);
		public RadialMenu GetOrCreateRadial(ScriptableObject editorKey)
		{
			if (av3Module.Params.Count == 0) {
				av3Module.InitForAvatar();
			}
			if (cachedMenu == null)
			{
				if (av3Module._runtime.emulator != null && av3Module._runtime.emulator.experimentalUseCustomGMMenu && RadialMenus != null)
				{
					cachedMenu = RadialMenus.GetValueOrDefault(editorKey);
					if (cachedMenu == null)
					{
						Av3RadialMenu radialMenu = new Av3RadialMenu(av3Module, false);
						RadialMenus[editorKey] = radialMenu;
						radialMenu.SetAv3(av3Module._runtime.avadesc.expressionsMenu);
						cachedMenu = radialMenu;
					}
				}
				else
				{
					cachedMenu = (RadialMenu)typeof(ModuleVrc3).GetMethod("GetOrCreateRadial",
						BindingFlags.NonPublic|BindingFlags.Instance).Invoke(
						av3Module, new object[]{editorKey, false});
					cachedMenu.Set(av3Module._runtime.avadesc.expressionsMenu);
				}
			}
			return cachedMenu;
		}
		public override VisualElement CreateInspectorGUI()
		{

			// UnityEngine.Debug.Log("Create Inspector GUI");
			var menu = (GestureManagerAv3Menu)TargetMenu;
			menu.lateUpdate += OnLateUpdateDelegate;
			LyumaAv3Runtime runtime = menu.Runtime;

			VRCAvatarDescriptor avadesc = runtime.avadesc;
			if (av3Module == null)
			{
				av3Module = new StubAv3Module(runtime, avadesc);
			}
			_root = new VisualElement();
			_root.Add(new IMGUIContainer(ManagerGui));
			foreach (var inspectorWindow in Resources.FindObjectsOfTypeAll<EditorWindow>().Where(window => window.titleContent.text == "Inspector")) {
				if (!inspectorWindow || inspectorWindow.GetAntiAliasing() == AntiAliasing) continue;

				inspectorWindow.SetAntiAliasing(AntiAliasing);
				// Dumb workaround method to trigger the internal MakeParentsSettingsMatchMe() method on the EditorWindow.
				inspectorWindow.minSize = inspectorWindow.minSize;
			}
			return _root;
		}

		static MethodInfo RadialMenu_UpdateRunning = typeof(RadialMenu).GetMethod("UpdateRunning",
			BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

		private void OnLateUpdateDelegate()
		{
			if (cachedMenu != null)
			{
				RadialMenu_UpdateRunning?.Invoke(cachedMenu, null);
			}
		}

		private void OnDisable()
		{
			var gmenu = (GestureManagerAv3Menu)TargetMenu;
			if (gmenu != null) {
				gmenu.lateUpdate -= OnLateUpdateDelegate;
			}
		}

		private void ResetMenu()
		{
			var gmenu = (GestureManagerAv3Menu)TargetMenu;
			if (RadialMenus != null) {
				RadialMenus.Remove(gmenu._cacheKey);
			}
			gmenu.RecreateCache();
			LyumaAv3Runtime runtime = gmenu.Runtime;
			VRCAvatarDescriptor avadesc = runtime.avadesc;
			av3Module = new StubAv3Module(runtime, avadesc);
		}

		private static GUIStyle _guiHandTitle = null;
		internal static GUIStyle GuiHandTitle => _guiHandTitle ?? (_guiHandTitle = new GUIStyle(GUI.skin.label)
		{
			fontSize = 12,
			fontStyle = FontStyle.Bold,
			alignment = TextAnchor.UpperCenter,
			padding = new RectOffset(10, 10, 10, 10)
		});

		private void ManagerGui () {
			var gmenu = (GestureManagerAv3Menu)TargetMenu;
			if (gmenu.Runtime.ResetAvatar || gmenu.Runtime.ResetAndHold)
			{
				if (menu != null)
				{
					menu.style.display = DisplayStyle.None;
				}
				// No GUI update until reset is finished.
				return;
			}
			if (av3Module != null && av3Module._doReset)
			{
				if (menu != null)
				{
					menu.style.display = DisplayStyle.None;
				}
				ResetMenu();
			}
			if (GameObject.Find("/GestureManager")) {
				EditorGUIUtility.PingObject(GameObject.Find("/GestureManager"));
				EditorGUILayout.HelpBox("WARNING! GestureManager was found in the scene. Use of the Gesture Manager editor may cause incorrect emulation in some cases. When finished with GestureManager, please remove them and Reset Avatar.", MessageType.Error);
				if (GUILayout.Button("Temporarily destroy GestureManager")) {
					GameObject foundGestureManager;
					while ((foundGestureManager = GameObject.Find("/GestureManager")) != null) {
						GameObject.DestroyImmediate(foundGestureManager);
					}
					gmenu.Runtime.ResetAvatar = true;
				}
			}
			GUILayout.BeginHorizontal();
			if (GUILayout.Button(gmenu.IsMenuOpen ? "Close menu" : "Open menu"))
			{
				gmenu.compact = true;
				gmenu.ToggleMenu();
			}

			var rect = EditorGUILayout.GetControlRect(false, 1, GUILayout.Width(120));
			GUILayout.EndHorizontal();
			if (gmenu.IsMenuOpen) {
				rect.height = 48;
				bool useLegacyMenu = !GUI.Toggle(rect, !gmenu.useLegacyMenu, "GestureManager\nRadial Menu", "Button");
				if (!useLegacyMenu && gmenu.useLegacyMenu)
				{
					// When switching back to GestureManager, recreate the menu.
					ResetMenu();
				}
				gmenu.useLegacyMenu = useLegacyMenu;

				GUILayout.BeginVertical(GUILayout.Height(gmenu.compact && gmenu.useLegacyMenu ? 10 : RadialMenu.Size + 100));
			}
			if (gmenu.useLegacyMenu) {
				gmenu.compact = EditorGUILayout.Toggle("Compact Options", gmenu.compact);
				EditorGUILayout.Space(4);
				rect = EditorGUILayout.GetControlRect(false, 0);
				rect.height = 1;
				EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 1));
				if (cachedMenu != null) {
					cachedMenu.style.display = DisplayStyle.None;
				}
				RenderButtonMenu();

				if (gmenu.IsMenuOpen) {
					// ensure these are matched with above (Same condition).
					// GUILayout.FlexibleSpace();
					GUILayout.EndVertical();
				}
				return;
			}
			EditorGUILayout.Space(10);
			menu = GetOrCreateRadial(gmenu._cacheKey);
			if (!gmenu.IsMenuOpen) {
				GUILayout.Label(
					"Expressions" +
					(gmenu.IsMenuOpen ? "" : " [Menu is closed]"),
					EditorStyles.boldLabel);
				menu.style.display = DisplayStyle.None;
				// No EndVertical() because we didn't do BeginVertical() if not IsMenuOpen.
				return;
			}

			GUILayout.Space(14);
			rect = EditorGUILayout.GetControlRect(false, 0);
			rect.height = 1;
			EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 1));
			GUILayout.Label("Radial Menu", GuiHandTitle);

			GUILayout.Label("", GUILayout.ExpandWidth(true), GUILayout.Height(RadialMenu.Size));
			if (gmenu.IsMenuOpen) {
				if (!(Event.current.type == EventType.Layout || Event.current.type == EventType.Used)) {
					menu.Rect = GUILayoutUtility.GetLastRect();
				}
				menu.Render(_root, menu.Rect);
				// float extraSize = RadialMenu.Size;
				menu.style.display = DisplayStyle.Flex;
				// if (extraSize > 0) GUILayout.Label("", GUILayout.ExpandWidth(true), GUILayout.Height(extraSize));
			}
			GUILayout.FlexibleSpace();
			GUILayout.EndVertical();
		}

	}
}
#endif
#endif
