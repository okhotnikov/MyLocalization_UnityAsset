namespace MLoc.Editor
{
    using System;
    using System.Linq;
    using MLoc.Data;
    using UnityEditor;
    using UnityEditor.UIElements;
    using UnityEngine;
    using UnityEngine.UIElements;

    [CustomPropertyDrawer(typeof(MyLocalizationTarget), true)]
    public class MyLocalizationTargetDataPropertyDrawer : PropertyDrawer
    {
        [SerializeField] VisualTreeAsset _mainTargetDataPropertyDrawerAsset;

        public override VisualElement CreatePropertyGUI(SerializedProperty property)
        {
            var root = _mainTargetDataPropertyDrawerAsset.Instantiate();
            var mainContainer = root.Query<VisualElement>("mainContainerView").First();
            mainContainer?.AddToClassList(EditorGUIUtility.isProSkin ? "ml-theme--dark" : "ml-theme--light");

            var dropdownTags = root.Query<CustomDropDown>("selectTagCustomDropdown").First();
            var selectionState = root.Query<Label>("selectionStateLabel").First();
            var resetButton = root.Query<Button>("resetTagButton").First();
            var tagProperty = property.FindPropertyRelative("_tagGuid");

            PopulateKeys(dropdownTags, MyLocalization.Instance);

            dropdownTags.RegisterValueChangedCallback(chEvent =>
            {
                if (!chEvent.target.Equals(chEvent.currentTarget))
                    return;

                tagProperty.stringValue = chEvent.newValue;
                property.serializedObject.ApplyModifiedProperties();
                UpdateSelectionState(selectionState, resetButton, dropdownTags, chEvent.newValue);
            });

            resetButton.clicked += () =>
            {
                tagProperty.stringValue = string.Empty;
                property.serializedObject.ApplyModifiedProperties();
                dropdownTags.ResetSelection();
                UpdateSelectionState(selectionState, resetButton, dropdownTags, string.Empty);
            };

            UpdateSelectionState(selectionState, resetButton, dropdownTags, tagProperty.stringValue);

            root.TrackPropertyValue(tagProperty, updated =>
                UpdateSelectionState(selectionState, resetButton, dropdownTags, updated.stringValue));
            return root;
        }

        internal static void PopulateKeys(CustomDropDown dropdownTags, MyLocalization myLoc)
        {
            if (myLoc?.ActiveDictionary != null)
            {
                foreach (var pair in myLoc.ActiveDictionary.TranslatePairs
                             .Where(pair => pair != null && !string.IsNullOrWhiteSpace(pair.LocalizedTag))
                             .OrderBy(pair => pair.LocalizedTag, StringComparer.Ordinal))
                {
                    dropdownTags.AddItem(pair.LocalizedTag, myLoc.GetInspectorText(pair));
                }
            }
        }

        private static void UpdateSelectionState(
            Label selectionState,
            Button resetButton,
            CustomDropDown dropdown,
            string selectedTag)
        {
            selectionState.RemoveFromClassList("ml-selection-state--success");
            selectionState.RemoveFromClassList("ml-selection-state--warning");

            if (string.IsNullOrWhiteSpace(selectedTag))
            {
                selectionState.text = "NOT SELECTED";
                resetButton.SetEnabled(false);
                dropdown.ResetSelection();
                return;
            }

            resetButton.SetEnabled(true);
            if (dropdown.SetValue(selectedTag))
            {
                selectionState.text = "CONNECTED";
                selectionState.AddToClassList("ml-selection-state--success");
                return;
            }

            dropdown.ShowUnavailableValue(selectedTag);
            selectionState.text = "KEY NOT FOUND";
            selectionState.AddToClassList("ml-selection-state--warning");
        }
    }
}
