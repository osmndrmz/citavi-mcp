using Newtonsoft.Json.Linq;

namespace CitaviMcp.AddOn.Mcp
{
    /// <summary>
    /// Builds tool input schemas (JSON Schema, object at top level).
    ///
    /// Deliberately limited to the subset every MCP client understands: no $ref, oneOf/anyOf/allOf,
    /// no type unions with "null", no additionalProperties. OpenAI (Codex) and Gemini (Antigravity,
    /// Gemini CLI) reject or silently drop those. Optional parameters are simply left out of "required".
    /// </summary>
    public sealed class Schema
    {
        private readonly JObject _properties = new JObject();
        private readonly JArray _required = new JArray();

        public static Schema Object() => new Schema();

        /// <summary>Common description for category paths.</summary>
        public const string CategoryPathHelp = "Category path, levels separated by \">\", e.g. \"Chapter 2 > Methods\"";

        /// <summary>Common description for person names.</summary>
        public const string PersonHelp = "\"Last name, First name\" or \"First name Last name\"";

        /// <summary>Common description for destructive confirmation flags.</summary>
        public const string ConfirmHelp = "Set to true only after the user has explicitly agreed. Nothing happens without true.";

        public Schema Str(string name, string description = null, bool required = false, string[] enumValues = null, string defaultValue = null)
        {
            var s = Base("string", description);
            if (enumValues != null) s["enum"] = new JArray(enumValues);
            if (defaultValue != null) s["default"] = defaultValue;
            return Add(name, s, required);
        }

        public Schema Int(string name, string description = null, bool required = false, int? min = null, int? max = null, int? defaultValue = null)
        {
            var s = Base("integer", description);
            if (min.HasValue) s["minimum"] = min.Value;
            if (max.HasValue) s["maximum"] = max.Value;
            if (defaultValue.HasValue) s["default"] = defaultValue.Value;
            return Add(name, s, required);
        }

        public Schema Num(string name, string description = null, bool required = false)
            => Add(name, Base("number", description), required);

        public Schema Bool(string name, string description = null, bool required = false, bool? defaultValue = null)
        {
            var s = Base("boolean", description);
            if (defaultValue.HasValue) s["default"] = defaultValue.Value;
            return Add(name, s, required);
        }

        public Schema StrArray(string name, string description = null, bool required = false, int? minItems = null)
        {
            var s = Base("array", description);
            s["items"] = new JObject { ["type"] = "string" };
            if (minItems.HasValue) s["minItems"] = minItems.Value;
            return Add(name, s, required);
        }

        /// <summary>Array of objects; <paramref name="item"/> describes one element.</summary>
        public Schema ObjArray(string name, Schema item, string description = null, bool required = false)
        {
            var s = Base("array", description);
            s["items"] = item.Build();
            return Add(name, s, required);
        }

        /// <summary>Nested object with known properties.</summary>
        public Schema Obj(string name, Schema shape, string description = null, bool required = false)
        {
            var s = shape.Build();
            if (description != null) s["description"] = description;
            return Add(name, s, required);
        }

        /// <summary>Free-form object (string keys, string values), e.g. a category mapping.</summary>
        public Schema StrMap(string name, string description = null, bool required = false)
        {
            // additionalProperties is avoided on purpose (Gemini); clients pass any keys anyway.
            return Add(name, Base("object", description), required);
        }

        public JObject Build()
        {
            var schema = new JObject { ["type"] = "object", ["properties"] = (JObject)_properties.DeepClone() };
            if (_required.Count > 0) schema["required"] = (JArray)_required.DeepClone();
            return schema;
        }

        private static JObject Base(string type, string description)
        {
            var s = new JObject { ["type"] = type };
            if (!string.IsNullOrEmpty(description)) s["description"] = description;
            return s;
        }

        private Schema Add(string name, JObject schema, bool required)
        {
            _properties[name] = schema;
            if (required) _required.Add(name);
            return this;
        }
    }
}
