using System;
using System.Collections.Generic;
using UnityEngine;

namespace WorldStudio.UnityAdapter
{
    /// <summary>A door that belongs to a layout graph edge. Closed doors are ignored by the NavMesh bake.</summary>
    public sealed class WorldStudioDoor : MonoBehaviour
    {
        public string edge, requires;
        /// <summary>door | locked | secret | gate</summary>
        public string kind = "door";
        public bool startsOpen;
        [Tooltip("Metres the door sinks into the floor when open.")]
        public float travel = 3f;
        public bool IsOpen { get; private set; }

        private Vector3 _closed;
        private bool _known;

        private void Awake() { Remember(); if (startsOpen) SetOpen(true); }
        private void Remember() { if (!_known) { _closed = transform.localPosition; _known = true; } }

        /// <summary>False when a key is required and <paramref name="hasKey"/> does not hold it.</summary>
        public bool TryOpen(Func<string, bool> hasKey)
        {
            if (IsOpen) return true;
            if (!string.IsNullOrEmpty(requires) && (hasKey == null || !hasKey(requires))) return false;
            SetOpen(true);
            return true;
        }

        public void SetOpen(bool open)
        {
            Remember();
            IsOpen = open;
            transform.localPosition = open ? _closed + Vector3.down * travel : _closed;
            var sprite = GetComponent<SpriteRenderer>();
            if (sprite != null) sprite.color = new Color(1, 1, 1, open ? 0.3f : 1f);
            foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = !open;
            foreach (var c in GetComponentsInChildren<Collider2D>(true)) c.enabled = !open;
        }
    }
}
