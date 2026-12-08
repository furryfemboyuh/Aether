using System;
using System.Globalization;
using Aether.Runtime.Logging;
using Newtonsoft.Json.Linq;

namespace Aether.Runtime.Modules
{
    /// <summary>A persisted, UI-editable value owned by a module.</summary>
    public abstract class Setting
    {
        public string Key { get; }
        public string Label { get; }
        public event Action? Changed;

        protected Setting(string key, string label) { Key = key; Label = label; }

        public abstract JToken Save();
        /// <summary>Loads a saved value. A value of the wrong shape is logged and the current value kept.</summary>
        public abstract void Load(JToken token);

        protected void RaiseChanged() => Events.Handlers.Raise(Changed, "Settings", $"setting '{Key}'");

        protected void Reject(JToken token)
            => Log.Warn("Settings", $"Setting '{Key}' ignored a saved value of the wrong type: {token.ToString(Newtonsoft.Json.Formatting.None)}");
    }

    public sealed class BoolSetting : Setting
    {
        private bool _value;
        public BoolSetting(string key, string label, bool defaultValue) : base(key, label) => _value = defaultValue;
        public bool Value { get => _value; set { if (_value == value) return; _value = value; RaiseChanged(); } }
        public override JToken Save() => new JValue(_value);
        public override void Load(JToken token) { if (token.Type == JTokenType.Boolean) Value = (bool)token; else Reject(token); }
    }

    public sealed class FloatSetting : Setting
    {
        private float _value;
        public float Min { get; }
        public float Max { get; }
        public float Step { get; }

        public FloatSetting(string key, string label, float defaultValue, float min, float max, float step) : base(key, label)
        {
            Min = min; Max = max; Step = step; _value = Clamp(defaultValue);
        }

        public float Value
        {
            get => _value;
            set { var v = Clamp(value); if (v.Equals(_value)) return; _value = v; RaiseChanged(); }
        }

        private float Clamp(float v) => float.IsNaN(v) ? Min : Math.Max(Min, Math.Min(Max, v));
        public override JToken Save() => new JValue(_value);
        public override void Load(JToken token)
        {
            if (token.Type == JTokenType.Float || token.Type == JTokenType.Integer) Value = (float)token; else Reject(token);
        }
    }

    public sealed class ChoiceSetting : Setting
    {
        private string _value;
        public string[] Options { get; }

        public ChoiceSetting(string key, string label, string[] options, string defaultValue) : base(key, label)
        {
            if (options == null || options.Length == 0) throw new ArgumentException("A choice needs at least one option.", nameof(options));
            Options = options;
            _value = Array.IndexOf(options, defaultValue) >= 0 ? defaultValue : options[0];
        }

        public string Value
        {
            get => _value;
            set { if (Array.IndexOf(Options, value) < 0 || value == _value) return; _value = value; RaiseChanged(); }
        }

        public int Index => Array.IndexOf(Options, _value);
        public void Next() => Value = Options[(Index + 1) % Options.Length];
        public override JToken Save() => new JValue(_value);
        public override void Load(JToken token)
        {
            if (token.Type == JTokenType.String && Array.IndexOf(Options, (string)token!) >= 0) Value = (string)token!; else Reject(token);
        }
    }

    /// <summary>A colour stored as upper-case #RRGGBB.</summary>
    public sealed class ColorSetting : Setting
    {
        private string _value;
        public ColorSetting(string key, string label, string defaultHex) : base(key, label)
            => _value = TryNormalize(defaultHex, out var n) ? n : "#FFFFFF";

        public string Value
        {
            get => _value;
            set { if (!TryNormalize(value, out var n) || n == _value) return; _value = n; RaiseChanged(); }
        }

        public static bool TryNormalize(string? hex, out string normalized)
        {
            normalized = "";
            if (hex == null || hex.Length != 7 || hex[0] != '#') return false;
            if (!int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return false;
            normalized = hex.ToUpperInvariant();
            return true;
        }

        public override JToken Save() => new JValue(_value);
        public override void Load(JToken token)
        {
            if (token.Type == JTokenType.String && TryNormalize((string)token!, out _)) Value = (string)token!; else Reject(token);
        }
    }
}
