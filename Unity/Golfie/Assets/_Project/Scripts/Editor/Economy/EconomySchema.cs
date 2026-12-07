using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Golfie.Editor.Economy
{
    internal static class EconomySchema
    {
        private static readonly Dictionary<string, Regex> Patterns = new(StringComparer.Ordinal);
        private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
        {
            "$schema", "$defs", "$ref", "title", "description", "type", "enum", "required", "properties",
            "patternProperties", "additionalProperties", "items", "minItems", "maxItems", "minProperties",
            "maxProperties", "minimum", "maximum", "minLength", "maxLength", "pattern"
        };

        internal static void Validate(JToken value, string schemaPath, string name)
        {
            var root = EconomyResources.ParseObject(File.ReadAllText(schemaPath));
            var errors = new List<string>();
            Check(value, root, name);
            if (errors.Count > 0) throw new ArgumentException(string.Join("\n", errors));

            void Check(JToken node, JToken schema, string path)
            {
                // Reject new schema features until their checks are implemented here.
                foreach (var keyword in ((JObject)schema).Properties())
                    if (!Keywords.Contains(keyword.Name)) throw new InvalidDataException("Unsupported authoring schema keyword: " + keyword.Name);
                if (schema["$ref"] is JValue reference)
                {
                    if (((JObject)schema).Count != 1) throw new InvalidDataException("Schema references must stand alone.");
                    string target = (string)reference;
                    if (!target.StartsWith("#/$defs/", StringComparison.Ordinal))
                        throw new InvalidDataException("The authoring schema uses an unsupported reference: " + target);
                    Check(node, root["$defs"]?[target.Substring(8)] ?? throw new InvalidDataException("Missing schema definition: " + target), path);
                    return;
                }
                string type = schema.Value<string>("type");
                bool validType = type switch
                {
                    "object" => node.Type == JTokenType.Object,
                    "array" => node.Type == JTokenType.Array,
                    "integer" => node.Type == JTokenType.Integer,
                    "number" => node.Type is JTokenType.Integer or JTokenType.Float,
                    "string" => node.Type == JTokenType.String,
                    "boolean" => node.Type == JTokenType.Boolean,
                    null => true,
                    _ => throw new InvalidDataException("Unsupported authoring schema type: " + type)
                };
                if (!validType) { errors.Add(path + " must be " + type + "."); return; }
                if (schema["enum"] is JArray options && !options.Any(option => JToken.DeepEquals(option, node)))
                    errors.Add(path + " has an unsupported value.");
                if (node.Type is JTokenType.Integer or JTokenType.Float)
                {
                    var number = (JValue)node;
                    if (node.Type == JTokenType.Float && (double.IsNaN((double)node) || double.IsInfinity((double)node)) ||
                        schema["minimum"] is JValue minimum && number.CompareTo(minimum) < 0 ||
                        schema["maximum"] is JValue maximum && number.CompareTo(maximum) > 0)
                        errors.Add(path + " is outside its allowed range.");
                }
                if (node is JValue text && text.Type == JTokenType.String)
                {
                    string content = text.Value<string>();
                    if (schema["minLength"] != null && content.Length < schema.Value<int>("minLength") ||
                        schema["maxLength"] != null && content.Length > schema.Value<int>("maxLength") ||
                        schema["pattern"] != null && !Matches(schema.Value<string>("pattern"), content))
                        errors.Add(path + " has an invalid ID or value format.");
                }
                if (node is JArray array)
                {
                    Count(array.Count, schema, "Items", path);
                    for (int i = 0; i < array.Count; i++) Check(array[i], schema["items"], path + "[" + i + "]");
                }
                if (node is not JObject item) return;
                Count(item.Count, schema, "Properties", path);
                if (schema["required"] is JArray required)
                    foreach (string member in required.Values<string>())
                        if (item[member] == null) errors.Add(path + "." + member + " is required.");
                foreach (var member in item.Properties())
                {
                    bool known = false;
                    if (schema["properties"]?[member.Name] is JToken direct)
                    {
                        Check(member.Value, direct, path + "." + member.Name);
                        known = true;
                    }
                    if (schema["patternProperties"] is JObject patterned)
                        foreach (var pattern in patterned.Properties())
                            if (Matches(pattern.Name, member.Name))
                            {
                                Check(member.Value, pattern.Value, path + "." + member.Name);
                                known = true;
                            }
                    if (!known && schema.Value<bool?>("additionalProperties") == false)
                        errors.Add(path + "." + member.Name + " is not a supported property or resource key.");
                }
            }

            void Count(int count, JToken schema, string suffix, string path)
            {
                if (schema["min" + suffix] != null && count < schema.Value<int>("min" + suffix) ||
                    schema["max" + suffix] != null && count > schema.Value<int>("max" + suffix))
                    errors.Add(path + " has an invalid number of entries.");
            }
        }

        private static bool Matches(string pattern, string value)
        {
            if (!Patterns.TryGetValue(pattern, out var regex))
                Patterns.Add(pattern, regex = new Regex(pattern, RegexOptions.CultureInvariant));
            var match = regex.Match(value);
            return match.Success && match.Length == value.Length;
        }
    }
}
