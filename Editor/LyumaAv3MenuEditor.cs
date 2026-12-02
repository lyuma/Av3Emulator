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

using System;
using System.Linq;
using Lyuma.Av3Emulator.Runtime;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Lyuma.Av3Emulator.Editor
{
	[CustomEditor(typeof(LyumaAv3Menu), true)]
	public class LyumaAv3MenuEditor : UnityEditor.Editor
	{
		private VRCExpressionsMenu _currentMenu;

		static class Styles
		{
			public static readonly GUIStyle ParameterizedButtonStyle = new GUIStyle(GUI.skin.button)
				{ richText = true };
		}

		protected LyumaAv3Menu TargetMenu {
			get {
				var menu = (LyumaAv3Menu)target;
				if (menu.ControllingMenu != null)
				{
					menu = menu.ControllingMenu;
				}
				return menu;
			}
		}

		public override void OnInspectorGUI()
		{
			var menu = TargetMenu;
			if (menu.ControllingMenu != null)
			{
				menu = menu.ControllingMenu;
			}
			GUILayout.BeginHorizontal();
			if (GUILayout.Button(menu.IsMenuOpen ? "Close menu" : "Open menu"))
			{
				menu.ToggleMenu();
			}

			GUILayout.EndHorizontal();

			RenderButtonMenu();
			EditorGUILayout.LabelField("Install Gesture Manager from VCC to use as radial menu.");
		}

		protected void RenderButtonMenu() {

			var menu = TargetMenu;
			if (menu.ControllingMenu != null)
			{
				menu = menu.ControllingMenu;
			}
			if (menu.Runtime == null) return;
			if (menu.RootMenu == null)
			{
				menu.RootMenu = (VRCExpressionsMenu)EditorGUILayout.ObjectField(new GUIContent("Expressions Menu"), null, typeof(VRCExpressionsMenu), false);
				return;
			}

			var isInRootMenu = menu.MenuStack.Count == 0;

			GUILayout.Label(
				(isInRootMenu ? "Expressions" : LabelizeMenu()) +
				(menu.IsMenuOpen ? "" : " [Menu is closed]"),
				EditorStyles.boldLabel);

			if (!menu.IsMenuOpen) {
				return;
			}

			_currentMenu = menu.MenuStack.Count == 0 ? menu.RootMenu : menu.MenuStack.Last().ExpressionsMenu;

			EditorGUI.BeginDisabledGroup(true);
			EditorGUILayout.ObjectField(_currentMenu, typeof(VRCExpressionsMenu), false);
			EditorGUI.EndDisabledGroup();

			var puppetIsOpen = menu.HasActiveControl();
			EditorGUI.BeginDisabledGroup(isInRootMenu && !puppetIsOpen);
			if (GUILayout.Button("Back"))
			{
				if (puppetIsOpen)
					menu.UserControlExit();
				else
					menu.UserBack();
			}
			EditorGUI.EndDisabledGroup();
			if (_currentMenu == null) {
				EditorGUILayout.LabelField("(This submenu is null)");
				return;
			}
			for (var controlIndex = 0; controlIndex < _currentMenu.controls.Count; controlIndex++)
			{
				var control = _currentMenu.controls[controlIndex];

				bool IsParametersCorrect()
				{
					if (menu.Runtime.ParameterNames == null) return true;

					return ParameterCorrect(control.parameter) && (
						control.subParameters == null || control.subParameters.All(ParameterCorrect));

					bool ParameterCorrect(VRCExpressionsMenu.Control.Parameter parameter) =>
						parameter == null || string.IsNullOrEmpty(parameter.name) || // it's not specified parameter
						menu.Runtime.ParameterNames.Contains(parameter.name); // it's in parameter list
				}

				if (!IsParametersCorrect())
				{
					GUILayout.Label(new GUIContent("Parameter not found in expression parameters for: " + control.name), Styles.ParameterizedButtonStyle, GUILayout.Height(36), GUILayout.MinWidth(40));
				}
				else
				{
					switch (control.type)
					{
						case VRCExpressionsMenu.Control.ControlType.Button:
							FromToggle(control, "Button");
							break;
						case VRCExpressionsMenu.Control.ControlType.Toggle:
							FromToggle(control, "Toggle");
							break;
						case VRCExpressionsMenu.Control.ControlType.SubMenu:
							FromSubMenu(control);
							break;
						case VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet:
							FromTwoAxis(control, controlIndex);
							break;
						case VRCExpressionsMenu.Control.ControlType.FourAxisPuppet:
							FromFourAxis(control, controlIndex);
							break;
						case VRCExpressionsMenu.Control.ControlType.RadialPuppet:
							FromRadial(control, controlIndex);
							break;
						default:
							throw new ArgumentOutOfRangeException();
					}
				}
			}

			if (_currentMenu.controls.Count == 0)
			{
				EditorGUILayout.LabelField("(This menu has no controls)");
			}
		}

		private string LabelizeMenu()
		{
			var menu = TargetMenu;

			var lastMenu = menu.MenuStack.Last();
			if (lastMenu.MandatedParam == null)
			{
				if (lastMenu.ExpressionsMenu == null) {
					return "SubMenu linked to null menu!";
				}
				return lastMenu.ExpressionsMenu.name;
			}

			return lastMenu.ExpressionsMenu.name + " (" + lastMenu.MandatedParam.name + " = " + lastMenu.MandatedParam.value + ")";
		}

		private void FromToggle(VRCExpressionsMenu.Control control, string labelType)
		{
			var menu = TargetMenu;

			var parameterName = control.parameter.name;
			var controlValue = control.value;

			var isActive = menu.IsVisualActive(parameterName, controlValue);

			EditorGUILayout.BeginHorizontal();
			if (GreenBackground(isActive, () => ParameterizedButton(control, parameterName, controlValue)))
			{
				menu.UserControlExit();
				menu.UserToggle(parameterName, controlValue);
			}
			LabelType(labelType);
			EditorGUILayout.EndHorizontal();
		}

		private void FromSubMenu(VRCExpressionsMenu.Control control)
		{
			var menu = TargetMenu;

			var parameterName = control.parameter.name;
			var wantedValue = control.value;

			EditorGUILayout.BeginHorizontal();
			if (ParameterizedButton(control, parameterName, wantedValue))
			{
				menu.UserControlExit();
				if (IsValidParameterName(parameterName))
				{
					menu.UserSubMenu(control.subMenu, parameterName, wantedValue);
				}
				else
				{
					menu.UserSubMenu(control.subMenu);
				}
			}
			LabelType("SubMenu");
			EditorGUILayout.EndHorizontal();
		}

		private bool CheckSubParameters(VRCExpressionsMenu.Control control, int len, string type)
		{
			if (control.subParameters == null || control.subParameters.Length < len || control.subParameters.Take(len).Any(a => a == null))
			{
				EditorGUILayout.HelpBox(type + "Puppet has null axes: " + control.name, MessageType.Warning);
				return false;
			}
			return true;
		}

		private void FromRadial(VRCExpressionsMenu.Control control, int controlIndex)
		{
			var menu = TargetMenu;

			SubControl(control, controlIndex, menu, "Radial");

			if (CheckSubParameters(control, 1, "Radial") && menu.IsActiveControl(controlIndex))
			{
				if (control.subParameters.Length > 0)
				{
					SliderFloat(menu, control.subParameters[0], "Rotation", 0f, 1f);
				}
			}
		}

		private void FromTwoAxis(VRCExpressionsMenu.Control control, int controlIndex)
		{
			var menu = TargetMenu;

			SubControl(control, controlIndex, menu, "TwoAxis");

			if (CheckSubParameters(control, 2, "TwoAxis") && menu.IsActiveControl(controlIndex))
			{
				var sanitySubParamLength = control.subParameters?.Length ?? 0;
				if (sanitySubParamLength > 0) SliderFloat(menu, control.subParameters[0], "Horizontal", -1f, 1f);
				if (sanitySubParamLength > 1) SliderFloat(menu, control.subParameters[1], "Vertical", -1f, 1f);

				DirectionalPuppetPad(menu, control);
			}
		}

		private void FromFourAxis(VRCExpressionsMenu.Control control, int controlIndex)
		{
			var menu = TargetMenu;

			if (control.subParameters == null || control.subParameters.Take(2).Any(a => a == null))
			{
				EditorGUILayout.HelpBox("FourAxisPuppet has null axes: " + control.name, MessageType.Warning);
				return;
			}

			SubControl(control, controlIndex, menu, "FourAxis");

			if (CheckSubParameters(control, 4, "FourAxis") && menu.IsActiveControl(controlIndex))
			{
				var sanitySubParamLength = control.subParameters?.Length ?? 0;
				if (sanitySubParamLength > 0) SliderFloat(menu, control.subParameters[0], "Up", 0f, 1f);
				if (sanitySubParamLength > 1) SliderFloat(menu, control.subParameters[1], "Right", 0f, 1f);
				if (sanitySubParamLength > 2) SliderFloat(menu, control.subParameters[2], "Down", 0f, 1f);
				if (sanitySubParamLength > 3) SliderFloat(menu, control.subParameters[3], "Left", 0f, 1f);

				DirectionalPuppetPad(menu, control);
			}
		}

		private static void DirectionalPuppetPad(LyumaAv3Menu menu, VRCExpressionsMenu.Control control)
		{
			var original = ReadDirectionalPuppet(menu, control);
			if (DrawPuppetPad(original, out var direction))
				ApplyDirectionalPuppet(menu, control, direction);
		}

		private static Vector2 ReadDirectionalPuppet(LyumaAv3Menu menu, VRCExpressionsMenu.Control control)
		{
			return control.type == VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet
				? new Vector2(Read(0), Read(1))
				: new Vector2(Read(1) - Read(3), Read(0) - Read(2));

			float Read(int slot) => slot < (control.subParameters?.Length ?? 0) ? menu.FindFloat(control.subParameters[slot]?.name) : 0f;
		}

		private static void ApplyDirectionalPuppet(LyumaAv3Menu menu, VRCExpressionsMenu.Control control, Vector2 direction)
		{
			var axis = Vector2.ClampMagnitude(direction, 1f);
			if (control.type == VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet)
			{
				Set(0, axis.x);
				Set(1, axis.y);
			}
			else
			{
				Set(0, Mathf.Max(0f, axis.y));
				Set(1, Mathf.Max(0f, axis.x));
				Set(2, Mathf.Max(0f, -axis.y));
				Set(3, Mathf.Max(0f, -axis.x));
			}

			void Set(int slot, float value)
			{
				string name = slot < (control.subParameters?.Length ?? 0) ? control.subParameters[slot]?.name : null;
				if (!string.IsNullOrEmpty(name))
					menu.UserFloat(name, value);
			}
		}

		private static bool DrawPuppetPad(Vector2 current, out Vector2 direction)
		{
			var bounds = EditorGUILayout.GetControlRect(false, 116f);
			float width = Mathf.Min(bounds.width, bounds.height);
			var pad = new Rect(bounds.center.x - width / 2f, bounds.y, width, width);
			float radius = Mathf.Max(1f, width / 2f - 8f);
			int id = GUIUtility.GetControlID("AV3 Puppet Pad".GetHashCode(), FocusType.Passive, pad);
			var input = Event.current;
			direction = current;
			switch (input.GetTypeForControl(id))
			{
				case EventType.MouseDown when input.button == 0 && pad.Contains(input.mousePosition):
					GUIUtility.hotControl = id;
					break;
				case EventType.MouseDrag when GUIUtility.hotControl == id:
					break;
				case EventType.MouseUp when input.button == 0 && GUIUtility.hotControl == id:
					GUIUtility.hotControl = 0;
					input.Use();
					return false;
				case EventType.Repaint:
					var background = EditorGUIUtility.isProSkin ? new Color(0.16f, 0.18f, 0.21f) : new Color(0.82f, 0.85f, 0.89f);
					var line = EditorGUIUtility.isProSkin ? new Color(0.39f, 0.43f, 0.48f) : new Color(0.49f, 0.54f, 0.59f);
					EditorGUI.DrawRect(pad, background);
					var center = pad.center;
					EditorGUI.DrawRect(new Rect(center.x - radius, center.y, radius * 2f, 1f), line);
					EditorGUI.DrawRect(new Rect(center.x, center.y - radius, 1f, radius * 2f), line);
					var point = center + radius * new Vector2(Mathf.Clamp(current.x, -1f, 1f), -Mathf.Clamp(current.y, -1f, 1f));
					EditorGUI.DrawRect(new Rect(point.x - 4f, point.y - 4f, 8f, 8f), EditorGUIUtility.isProSkin ? Color.white : Color.black);
					return false;
				default:
					return false;
			}

			Vector2 offset = (input.mousePosition - pad.center) / radius;
			direction = new Vector2(offset.x, -offset.y);
			GUI.changed = true;
			input.Use();
			return true;
		}

		private void SubControl(VRCExpressionsMenu.Control control, int controlIndex, LyumaAv3Menu menu, string labelType)
		{
			var parameterName = control.parameter?.name;
			var intGate = menu.Runtime.Ints.Find(param => param.name == parameterName);
			var wantedValue = intGate != null ? control.value : (int)control.value;
			var isActive = intGate != null ? intGate.value == wantedValue : menu.IsVisualActive(parameterName, wantedValue);

			EditorGUILayout.BeginHorizontal();
			if (GreenBackground(isActive || menu.IsActiveControl(controlIndex), () => ParameterizedButton(control, parameterName, wantedValue)))
			{
				bool wasActive = menu.IsActiveControl(controlIndex);
				menu.UserControlExit();
				if (!wasActive)
				{
					if (IsValidParameterName(parameterName))
					{
						menu.UserControlEnter(controlIndex, parameterName, wantedValue);
					}
					else
					{
						menu.UserControlEnter(controlIndex);
					}
				}
			}

			LabelType(labelType);
			EditorGUILayout.EndHorizontal();
		}

		private static void SliderFloat(LyumaAv3Menu menu, VRCExpressionsMenu.Control.Parameter subParam, string intent, float left, float right)
		{
			if (subParam == null || subParam.name == "")
			{
				EditorGUI.BeginDisabledGroup(true);
				EditorGUILayout.Slider(intent, 0, left, right);
				EditorGUI.EndDisabledGroup();
				return;
			}

			menu.UserFloat(subParam.name, EditorGUILayout.Slider(intent + " (" + subParam.name + ")", menu.FindFloat(subParam.name), left, right));
		}

		private bool ParameterizedButton(VRCExpressionsMenu.Control control, string parameterName, float wantedValue)
		{
			var hasParameter = IsValidParameterName(parameterName);
			return GUILayout.Button(
				new GUIContent(control.name + (hasParameter ? " (" + parameterName + " = " + wantedValue + ")" : ""),
					control.icon), Styles.ParameterizedButtonStyle, GUILayout.Height(36), GUILayout.MinWidth(40));
		}

		private static T GreenBackground<T>(bool isActive, Func<T> inside)
		{
			var col = GUI.color;
			try
			{
				if (isActive) GUI.color = Color.green;
				return inside();
			}
			finally
			{
				GUI.color = col;
			}
		}

		private static void LabelType(string toggle)
		{
			EditorGUILayout.LabelField(toggle, GUILayout.Width(70), GUILayout.ExpandHeight(true));
		}

		private static bool IsValidParameterName(string parameterName)
		{
			return !string.IsNullOrEmpty(parameterName);
		}
	}
}
