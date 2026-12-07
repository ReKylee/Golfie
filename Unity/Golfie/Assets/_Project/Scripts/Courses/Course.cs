using System;
using Sirenix.OdinInspector;
using UnityEngine;

namespace Golfie.Courses
{
    [Serializable]
    public sealed class Course
    {
        [SerializeField, MinValue(1), LabelText("ID")]
        [Tooltip("Permanent course ID shared with Remote Config and saved progress.")]
        private int id;

        [SerializeField, Required]
        [Tooltip("Address of the playable content.")]
        private string address;

        public int Id => id;
        public string Address => address;
    }
}
