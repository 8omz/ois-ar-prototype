using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OIS.Core
{
    /// <summary>
    /// Zero-dependency deterministic JSON serializer/deserializer for ois.roomlayout/0.1.
    /// Keeps OIS.Core free of external assembly dependencies so unit tests run anywhere.
    /// </summary>
    public static class RoomLayoutSerializer
    {
        public static string Serialize(RoomLayout layout)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));

            var sb = new StringBuilder(1024);
            WriteLayout(sb, layout, 0);
            sb.AppendLine();
            return sb.ToString();
        }

        public static RoomLayout Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new ArgumentException("JSON input cannot be empty.", nameof(json));

            var parser = new JsonParser(json);
            var root = parser.ParseValue() as Dictionary<string, object>
                       ?? throw new FormatException("Root JSON value must be an object.");

            var layout = new RoomLayout
            {
                Schema = GetString(root, "schema", "ois.roomlayout/0.1"),
                Units = GetString(root, "units", "meters"),
                CoordinateSystem = GetString(root, "coordinateSystem", "unity-lh-yup"),
                Source = ParseSource(GetDict(root, "source")),
                Levels = new List<RoomLevel>()
            };

            if (root.TryGetValue("levels", out object levelsObj) && levelsObj is List<object> levelsList)
            {
                foreach (object item in levelsList)
                {
                    if (item is Dictionary<string, object> lvlDict)
                        layout.Levels.Add(ParseLevel(lvlDict));
                }
            }

            return layout;
        }

        private static RoomSource ParseSource(Dictionary<string, object> dict)
        {
            if (dict == null) return new RoomSource();
            return new RoomSource
            {
                Kind = GetString(dict, "kind", "xr-simulation"),
                Device = GetString(dict, "device", "editor"),
                CapturedUtc = GetString(dict, "capturedUtc", "")
            };
        }

        private static RoomLevel ParseLevel(Dictionary<string, object> dict)
        {
            var level = new RoomLevel
            {
                Id = GetString(dict, "id", "L0"),
                Elevation = GetFloat(dict, "elevation", 0f),
                CeilingHeight = GetFloat(dict, "ceilingHeight", 2.5f),
                Floor = ParseFloor(GetDict(dict, "floor")),
                Walls = new List<WallData>(),
                Openings = new List<OpeningData>(),
                Furniture = new List<FurnitureInstanceData>()
            };

            if (dict.TryGetValue("walls", out object wallsObj) && wallsObj is List<object> wallsList)
            {
                foreach (object w in wallsList)
                {
                    if (w is Dictionary<string, object> wd)
                    {
                        level.Walls.Add(new WallData
                        {
                            Id = GetString(wd, "id", ""),
                            A = GetFloatArray(wd, "a", 2),
                            B = GetFloatArray(wd, "b", 2),
                            Height = GetFloat(wd, "height", 2.5f),
                            Thickness = GetFloat(wd, "thickness", 0.1f),
                            Color = GetString(wd, "color", "#E8E4DC")
                        });
                    }
                }
            }

            if (dict.TryGetValue("openings", out object opObj) && opObj is List<object> opList)
            {
                foreach (object o in opList)
                {
                    if (o is Dictionary<string, object> od)
                    {
                        level.Openings.Add(new OpeningData
                        {
                            Type = GetString(od, "type", "door"),
                            Wall = GetString(od, "wall", ""),
                            Offset = GetFloat(od, "offset", 0f),
                            Width = GetFloat(od, "width", 0.9f),
                            Height = GetFloat(od, "height", 2.0f)
                        });
                    }
                }
            }

            if (dict.TryGetValue("furniture", out object furnObj) && furnObj is List<object> furnList)
            {
                foreach (object f in furnList)
                {
                    if (f is Dictionary<string, object> fd)
                    {
                        level.Furniture.Add(new FurnitureInstanceData
                        {
                            Id = GetString(fd, "id", ""),
                            CatalogId = GetString(fd, "catalogId", ""),
                            Source = GetString(fd, "source", "stock"),
                            Position = GetFloatArray(fd, "position", 3),
                            RotationY = GetFloat(fd, "rotationY", 0f),
                            Scale = GetFloatArray(fd, "scale", 3, 1f)
                        });
                    }
                }
            }

            return level;
        }

        private static FloorData ParseFloor(Dictionary<string, object> dict)
        {
            var floor = new FloorData { Polygon = new List<float[]>() };
            if (dict != null && dict.TryGetValue("polygon", out object polyObj) && polyObj is List<object> polyList)
            {
                foreach (object pt in polyList)
                {
                    if (pt is List<object> coords && coords.Count >= 2)
                        floor.Polygon.Add(new[] { ToFloat(coords[0]), ToFloat(coords[1]) });
                }
            }
            return floor;
        }

        private static void WriteLayout(StringBuilder sb, RoomLayout layout, int indent)
        {
            sb.Append("{\n");
            Indent(sb, indent + 2); sb.Append("\"schema\": "); WriteStr(sb, layout.Schema); sb.Append(",\n");
            Indent(sb, indent + 2); sb.Append("\"units\": "); WriteStr(sb, layout.Units); sb.Append(",\n");
            Indent(sb, indent + 2); sb.Append("\"coordinateSystem\": "); WriteStr(sb, layout.CoordinateSystem); sb.Append(",\n");

            Indent(sb, indent + 2); sb.Append("\"source\": {\n");
            var src = layout.Source ?? new RoomSource();
            Indent(sb, indent + 4); sb.Append("\"kind\": "); WriteStr(sb, src.Kind); sb.Append(",\n");
            Indent(sb, indent + 4); sb.Append("\"device\": "); WriteStr(sb, src.Device); sb.Append(",\n");
            Indent(sb, indent + 4); sb.Append("\"capturedUtc\": "); WriteStr(sb, src.CapturedUtc); sb.Append("\n");
            Indent(sb, indent + 2); sb.Append("},\n");

            Indent(sb, indent + 2); sb.Append("\"levels\": [\n");
            var levels = layout.Levels ?? new List<RoomLevel>();
            for (int i = 0; i < levels.Count; i++)
            {
                WriteLevel(sb, levels[i], indent + 4);
                if (i < levels.Count - 1) sb.Append(",");
                sb.Append("\n");
            }
            Indent(sb, indent + 2); sb.Append("]\n");
            Indent(sb, indent); sb.Append("}");
        }

        private static void WriteLevel(StringBuilder sb, RoomLevel lvl, int indent)
        {
            Indent(sb, indent); sb.Append("{\n");
            Indent(sb, indent + 2); sb.Append("\"id\": "); WriteStr(sb, lvl.Id); sb.Append(",\n");
            Indent(sb, indent + 2); sb.Append("\"elevation\": "); WriteNum(sb, lvl.Elevation); sb.Append(",\n");
            Indent(sb, indent + 2); sb.Append("\"ceilingHeight\": "); WriteNum(sb, lvl.CeilingHeight); sb.Append(",\n");

            Indent(sb, indent + 2); sb.Append("\"floor\": {\n");
            Indent(sb, indent + 4); sb.Append("\"polygon\": [");
            var poly = lvl.Floor?.Polygon ?? new List<float[]>();
            for (int i = 0; i < poly.Count; i++)
            {
                WriteFloatArrayInline(sb, poly[i]);
                if (i < poly.Count - 1) sb.Append(", ");
            }
            sb.Append("]\n");
            Indent(sb, indent + 2); sb.Append("},\n");

            Indent(sb, indent + 2); sb.Append("\"walls\": [\n");
            var walls = lvl.Walls ?? new List<WallData>();
            for (int i = 0; i < walls.Count; i++)
            {
                var w = walls[i];
                Indent(sb, indent + 4); sb.Append("{ \"id\": "); WriteStr(sb, w.Id);
                sb.Append(", \"a\": "); WriteFloatArrayInline(sb, w.A);
                sb.Append(", \"b\": "); WriteFloatArrayInline(sb, w.B);
                sb.Append(", \"height\": "); WriteNum(sb, w.Height);
                sb.Append(", \"thickness\": "); WriteNum(sb, w.Thickness);
                sb.Append(", \"color\": "); WriteStr(sb, w.Color);
                sb.Append(" }");
                if (i < walls.Count - 1) sb.Append(",");
                sb.Append("\n");
            }
            Indent(sb, indent + 2); sb.Append("],\n");

            Indent(sb, indent + 2); sb.Append("\"openings\": [\n");
            var ops = lvl.Openings ?? new List<OpeningData>();
            for (int i = 0; i < ops.Count; i++)
            {
                var o = ops[i];
                Indent(sb, indent + 4); sb.Append("{ \"type\": "); WriteStr(sb, o.Type);
                sb.Append(", \"wall\": "); WriteStr(sb, o.Wall);
                sb.Append(", \"offset\": "); WriteNum(sb, o.Offset);
                sb.Append(", \"width\": "); WriteNum(sb, o.Width);
                sb.Append(", \"height\": "); WriteNum(sb, o.Height);
                sb.Append(" }");
                if (i < ops.Count - 1) sb.Append(",");
                sb.Append("\n");
            }
            Indent(sb, indent + 2); sb.Append("],\n");

            Indent(sb, indent + 2); sb.Append("\"furniture\": [\n");
            var furn = lvl.Furniture ?? new List<FurnitureInstanceData>();
            for (int i = 0; i < furn.Count; i++)
            {
                var f = furn[i];
                Indent(sb, indent + 4); sb.Append("{ \"id\": "); WriteStr(sb, f.Id);
                sb.Append(", \"catalogId\": "); WriteStr(sb, f.CatalogId);
                sb.Append(", \"source\": "); WriteStr(sb, f.Source);
                sb.Append(", \"position\": "); WriteFloatArrayInline(sb, f.Position);
                sb.Append(", \"rotationY\": "); WriteNum(sb, f.RotationY);
                sb.Append(", \"scale\": "); WriteFloatArrayInline(sb, f.Scale);
                sb.Append(" }");
                if (i < furn.Count - 1) sb.Append(",");
                sb.Append("\n");
            }
            Indent(sb, indent + 2); sb.Append("]\n");
            Indent(sb, indent); sb.Append("}");
        }

        private static void Indent(StringBuilder sb, int count) => sb.Append(' ', count);

        private static void WriteNum(StringBuilder sb, float val)
        {
            if (float.IsNaN(val) || float.IsInfinity(val)) val = 0f;
            sb.Append(val.ToString("0.###", CultureInfo.InvariantCulture));
        }

        private static void WriteFloatArrayInline(StringBuilder sb, float[] arr)
        {
            sb.Append('[');
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    WriteNum(sb, arr[i]);
                    if (i < arr.Length - 1) sb.Append(", ");
                }
            }
            sb.Append(']');
        }

        private static void WriteStr(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (!string.IsNullOrEmpty(value))
            {
                foreach (char c in value)
                {
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default: sb.Append(c); break;
                    }
                }
            }
            sb.Append('"');
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
            => d != null && d.TryGetValue(key, out object v) ? v as Dictionary<string, object> : null;

        private static string GetString(Dictionary<string, object> d, string key, string fallback)
            => d != null && d.TryGetValue(key, out object v) && v != null ? v.ToString() : fallback;

        private static float GetFloat(Dictionary<string, object> d, string key, float fallback)
            => d != null && d.TryGetValue(key, out object v) && v != null ? ToFloat(v) : fallback;

        private static float[] GetFloatArray(Dictionary<string, object> d, string key, int len, float fill = 0f)
        {
            var res = new float[len];
            for (int i = 0; i < len; i++) res[i] = fill;
            if (d != null && d.TryGetValue(key, out object v) && v is List<object> list)
            {
                for (int i = 0; i < Math.Min(len, list.Count); i++)
                    res[i] = ToFloat(list[i]);
            }
            return res;
        }

        private static float ToFloat(object v)
        {
            if (v is double dv) return (float)dv;
            if (v is float fv) return fv;
            if (v is int iv) return iv;
            if (v is long lv) return lv;
            return float.TryParse(v?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float p) ? p : 0f;
        }

        private sealed class JsonParser
        {
            private readonly string _s;
            private int _pos;

            public JsonParser(string s) => _s = s;

            public object ParseValue()
            {
                SkipWhitespace();
                if (_pos >= _s.Length) throw new FormatException("Unexpected end of JSON.");
                char c = _s[_pos];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't' || c == 'f') return ParseBool();
                if (c == 'n') return ParseNull();
                if (c == '-' || char.IsDigit(c)) return ParseNumber();
                throw new FormatException($"Unexpected char '{c}' at position {_pos}.");
            }

            private Dictionary<string, object> ParseObject()
            {
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                _pos++; // {
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == '}') { _pos++; return dict; }

                while (true)
                {
                    SkipWhitespace();
                    string key = ParseString();
                    SkipWhitespace();
                    Expect(':');
                    object val = ParseValue();
                    dict[key] = val;
                    SkipWhitespace();
                    if (_pos < _s.Length && _s[_pos] == ',') { _pos++; continue; }
                    if (_pos < _s.Length && _s[_pos] == '}') { _pos++; break; }
                    throw new FormatException($"Expected ',' or '}}' at position {_pos}.");
                }
                return dict;
            }

            private List<object> ParseArray()
            {
                var list = new List<object>();
                _pos++; // [
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == ']') { _pos++; return list; }

                while (true)
                {
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (_pos < _s.Length && _s[_pos] == ',') { _pos++; continue; }
                    if (_pos < _s.Length && _s[_pos] == ']') { _pos++; break; }
                    throw new FormatException($"Expected ',' or ']' at position {_pos}.");
                }
                return list;
            }

            private string ParseString()
            {
                Expect('"');
                var sb = new StringBuilder();
                while (_pos < _s.Length)
                {
                    char c = _s[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && _pos < _s.Length)
                    {
                        char esc = _s[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 <= _s.Length && int.TryParse(_s.Substring(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int cp))
                                {
                                    sb.Append((char)cp);
                                    _pos += 4;
                                }
                                break;
                            default: sb.Append(esc); break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                throw new FormatException("Unterminated string.");
            }

            private double ParseNumber()
            {
                int start = _pos;
                while (_pos < _s.Length && (char.IsDigit(_s[_pos]) || _s[_pos] == '-' || _s[_pos] == '+' || _s[_pos] == '.' || _s[_pos] == 'e' || _s[_pos] == 'E'))
                    _pos++;
                string token = _s.Substring(start, _pos - start);
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    return d;
                throw new FormatException($"Invalid number '{token}'.");
            }

            private bool ParseBool()
            {
                if (_s.Substring(_pos).StartsWith("true", StringComparison.Ordinal)) { _pos += 4; return true; }
                if (_s.Substring(_pos).StartsWith("false", StringComparison.Ordinal)) { _pos += 5; return false; }
                throw new FormatException($"Invalid boolean at {_pos}.");
            }

            private object ParseNull()
            {
                if (_s.Substring(_pos).StartsWith("null", StringComparison.Ordinal)) { _pos += 4; return null; }
                throw new FormatException($"Invalid null at {_pos}.");
            }

            private void SkipWhitespace()
            {
                while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos])) _pos++;
            }

            private void Expect(char expected)
            {
                if (_pos >= _s.Length || _s[_pos] != expected)
                    throw new FormatException($"Expected '{expected}' at position {_pos}.");
                _pos++;
            }
        }
    }
}
