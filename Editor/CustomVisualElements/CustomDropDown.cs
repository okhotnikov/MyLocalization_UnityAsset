namespace MLoc.Editor
{
    using System;
    using System.Collections.Generic;
    using UnityEditor.UIElements;
    using UnityEngine.UIElements;

    public class CustomDropDown : VisualElement
    {
        private readonly VisualElement _headerContainer;
        private readonly VisualElement _dropDownContainer;
        private readonly ScrollView _itemsContainer;
        private readonly ToolbarSearchField _filterTextField;
        private readonly Label _headerLabel;
        private readonly Label _selectedTagNameLabel;
        private readonly Label _selectedTagTextLabel;
        private readonly Label _resultsLabel;
        private readonly Label _emptyStateLabel;
        private readonly Button _toggleButton;

        private readonly Dictionary<string, (string Text, VisualElement Container)> _items = new ();

        private bool _isExpanded;
        private string _selectedLocalizationTag;

        public CustomDropDown()
        {
            focusable = false;
            AddToClassList("custom-dropdown");

            _headerContainer = new VisualElement();
            _headerContainer.AddToClassList("dropdown-header-container");

            Add(_headerContainer);

            var headerCopy = new VisualElement();
            headerCopy.AddToClassList("dropdown-header-copy");

            _headerLabel = new Label("Selected key");
            _headerLabel.AddToClassList("dropdown-caption");

            _selectedTagNameLabel = new Label("Choose a localization key") { enableRichText = false };
            _selectedTagNameLabel.AddToClassList("dropdown-selected-key");
            _selectedTagNameLabel.pickingMode = PickingMode.Ignore;

            _selectedTagTextLabel = new Label("No key selected");
            _selectedTagTextLabel.AddToClassList("dropdown-selected-text");
            _selectedTagTextLabel.pickingMode = PickingMode.Ignore;

            headerCopy.Add(_headerLabel);
            headerCopy.Add(_selectedTagNameLabel);
            headerCopy.Add(_selectedTagTextLabel);

            _toggleButton = new Button(ToggleDropDown)
            {
                text = "Choose",
                tooltip = "Open the localization key selector."
            };
            _toggleButton.AddToClassList("dropdown-toggle-button");
            _headerContainer.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target != _toggleButton)
                    ToggleDropDown();
            });

            _headerContainer.Add(headerCopy);
            _headerContainer.Add(_toggleButton);

            _dropDownContainer = new VisualElement();
            _dropDownContainer.AddToClassList("dropdown-container");
            _dropDownContainer.style.display = DisplayStyle.None;
            Add(_dropDownContainer);

            var searchRow = new VisualElement();
            searchRow.AddToClassList("dropdown-search-row");

            _filterTextField = new ToolbarSearchField
            {
                placeholderText = "Search key or translated text\u2026"
            };
            _filterTextField.AddToClassList("dropdown-search-field");

            _resultsLabel = new Label("0 keys");
            _resultsLabel.AddToClassList("dropdown-results");

            searchRow.Add(_filterTextField);
            searchRow.Add(_resultsLabel);
            _dropDownContainer.Add(searchRow);

            _itemsContainer = new ScrollView(ScrollViewMode.Vertical);
            _itemsContainer.AddToClassList("dropdown-items");
            _dropDownContainer.Add(_itemsContainer);

            _emptyStateLabel = new Label("No localization keys match your search.");
            _emptyStateLabel.AddToClassList("dropdown-empty-state");
            _emptyStateLabel.style.display = DisplayStyle.None;
            _dropDownContainer.Add(_emptyStateLabel);

            _filterTextField.RegisterValueChangedCallback(changeEvent =>
                ApplyFilter(changeEvent.newValue));
            RegisterCallback<KeyDownEvent>(keyEvent =>
            {
                if (keyEvent.keyCode != UnityEngine.KeyCode.Escape || !_isExpanded)
                    return;

                SetExpanded(false);
                keyEvent.StopPropagation();
            });

            UpdateFilterResult(0);
        }

        private void ToggleDropDown() => SetExpanded(!_isExpanded);

        private void SetExpanded(bool expanded)
        {
            _isExpanded = expanded;
            _dropDownContainer.style.display = expanded ? DisplayStyle.Flex : DisplayStyle.None;
            _toggleButton.text = expanded ? "Close" : "Choose";
            _toggleButton.tooltip = expanded
                ? "Close the localization key selector."
                : "Open the localization key selector.";
            EnableInClassList("custom-dropdown--expanded", expanded);
            if (expanded)
                _filterTextField.Focus();
            else
                _toggleButton.Focus();
        }

        public bool SetValue(string locTag)
        {
            if (string.IsNullOrEmpty(locTag) || !_items.TryGetValue(locTag, out var item))
                return false;

            SetSelectedTag(locTag, item.Text);
            return true;
        }

        public void ShowUnavailableValue(string locTag)
        {
            _selectedLocalizationTag = locTag;
            _selectedTagNameLabel.text = locTag;
            _selectedTagNameLabel.tooltip = locTag;
            _selectedTagTextLabel.text = "Not found in the active dictionary";
            _selectedTagTextLabel.tooltip = _selectedTagTextLabel.text;
            AddToClassList("custom-dropdown--invalid");
        }

        public void ResetSelection()
        {
            _selectedLocalizationTag = null;
            _selectedTagNameLabel.text = "Choose a localization key";
            _selectedTagNameLabel.tooltip = string.Empty;
            _selectedTagTextLabel.text = "No key selected";
            _selectedTagTextLabel.tooltip = string.Empty;
            RemoveFromClassList("custom-dropdown--invalid");
        }

        public void AddItem(string locTag, string locText)
        {
            if (string.IsNullOrWhiteSpace(locTag) || _items.ContainsKey(locTag))
                return;

            var safeText = locText ?? string.Empty;
            var itemContainer = new VisualElement { focusable = true };
            itemContainer.AddToClassList("dropdown-item");

            var locTagLabel = new Label(locTag)
            {
                enableRichText = false,
                tooltip = locTag
            };
            locTagLabel.AddToClassList("dropdown-tag");

            var locTextLabel = new Label(string.IsNullOrWhiteSpace(safeText) ? "Missing translation" : safeText)
            {
                tooltip = safeText
            };
            locTextLabel.AddToClassList("dropdown-text");
            if (string.IsNullOrWhiteSpace(safeText))
                locTextLabel.AddToClassList("dropdown-text--missing");

            itemContainer.Add(locTagLabel);
            itemContainer.Add(locTextLabel);

            void Select()
            {
                var previousValue = _selectedLocalizationTag;
                SetSelectedTag(locTag, safeText);
                NotifyValueChanged(previousValue, locTag);
                SetExpanded(false);
            }

            itemContainer.RegisterCallback<ClickEvent>(evt =>
            {
                Select();
                evt.StopPropagation();
            });
            itemContainer.RegisterCallback<NavigationSubmitEvent>(evt =>
            {
                Select();
                evt.StopPropagation();
            });

            itemContainer.RegisterCallback<FocusEvent>(_ => _itemsContainer.ScrollTo(itemContainer));
            _itemsContainer.Add(itemContainer);
            _items.Add(locTag, (safeText, itemContainer));
            UpdateFilterResult(_items.Count);
        }

        public void ClearItems()
        {
            foreach (var (_, item) in _items.Values)
                item.RemoveFromHierarchy();

            _items.Clear();
            _filterTextField.SetValueWithoutNotify(string.Empty);
            ResetSelection();
            UpdateFilterResult(0);
        }

        public void RegisterValueChangedCallback(EventCallback<ChangeEvent<string>> callback)
        {
            RegisterCallback(callback);
        }

        private void ApplyFilter(string searchValue)
        {
            var search = searchValue?.Trim() ?? string.Empty;
            var visibleCount = 0;

            foreach (var (locTag, item) in _items)
            {
                var visible = string.IsNullOrEmpty(search) ||
                              locTag.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                              item.Text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
                item.Container.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible)
                    visibleCount++;
            }

            UpdateFilterResult(visibleCount);
        }

        private void UpdateFilterResult(int visibleCount)
        {
            _resultsLabel.text = visibleCount == _items.Count
                ? $"{_items.Count:N0} keys"
                : $"{visibleCount:N0} of {_items.Count:N0}";
            _emptyStateLabel.text = _items.Count == 0
                ? "No localization keys are available in the active dictionary."
                : "No localization keys match your search.";
            _emptyStateLabel.style.display = visibleCount == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _itemsContainer.style.display = visibleCount == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void NotifyValueChanged(string previousValue, string newValue)
        {
            using (var changeEvent = ChangeEvent<string>.GetPooled(previousValue, newValue))
            {
                changeEvent.target = this;
                SendEvent(changeEvent);
            }
        }

        private void SetSelectedTag(string tag, string text)
        {
            _selectedLocalizationTag = tag;
            _selectedTagNameLabel.text = tag;
            _selectedTagNameLabel.tooltip = tag;
            _selectedTagTextLabel.text = string.IsNullOrWhiteSpace(text) ? "Missing translation" : text;
            _selectedTagTextLabel.tooltip = text;
            RemoveFromClassList("custom-dropdown--invalid");
        }

        private void SetHeaderText(string text)
        {
            _headerLabel.text = string.IsNullOrWhiteSpace(text) ? "Selected key" : text;
        }

#pragma warning disable CS0618 // Type or member is obsolete
        public new class UxmlFactory : UxmlFactory<CustomDropDown, UxmlTraits>
        {
        }

        public new class UxmlTraits : VisualElement.UxmlTraits
        {
            private readonly UxmlStringAttributeDescription _headerText = new ()
                { name = "header-text", defaultValue = "Selected key" };

            public override void Init(VisualElement ve, IUxmlAttributes bag, CreationContext cc)
            {
                base.Init(ve, bag, cc);

                if (ve is CustomDropDown customDropDown)
                    customDropDown.SetHeaderText(_headerText.GetValueFromBag(bag, cc));
            }
        }
#pragma warning restore CS0618 // Type or member is obsolete
    }
}
