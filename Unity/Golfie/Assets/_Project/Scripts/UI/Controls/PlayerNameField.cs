using System;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Golfie.UI
{
    /// <summary>
    /// Shows the full Unity player name at rest and edits only the part before its generated suffix.
    /// </summary>
    public sealed class PlayerNameField : MonoBehaviour
    {
        [SerializeField, Required] private TMP_InputField input;
        [SerializeField, Required] private Button save;

        private string _fullName, _editableName;
        private bool _edited;

        public event Action Edited;
        public event Action<string> Submitted;

        public void Show(string fullName, bool canEdit, bool resetDraft)
        {
            fullName ??= string.Empty;
            if (_fullName != fullName)
            {
                _fullName = fullName;
                int suffix = fullName.LastIndexOf('#');
                _editableName = suffix < 0 ? fullName : fullName.Substring(0, suffix);
            }

            if (resetDraft) _edited = false;
            if (resetDraft || !canEdit) input.DeactivateInputField();
            input.interactable = canEdit;
            if (!input.isFocused) EndEdit();
            RefreshSave();
        }

        public void BeginEdit()
        {
            if (!_edited) input.SetTextWithoutNotify(_editableName);
            input.characterLimit = 50;
        }

        public void EndEdit()
        {
            if (_edited) return;
            // The suffix does not count against Unity's editable character limit.
            input.characterLimit = 0;
            input.SetTextWithoutNotify(_fullName);
        }

        public void Edit()
        {
            _edited = input.text != _fullName && input.text != _editableName;
            RefreshSave();
            Edited?.Invoke();
        }

        private void RefreshSave()
        {
            save.gameObject.SetActive(_edited);
            save.interactable = _edited && input.interactable && !string.IsNullOrWhiteSpace(input.text);
        }

        public void Submit()
        {
            if (save.interactable) Submitted?.Invoke(input.text);
        }
    }
}
