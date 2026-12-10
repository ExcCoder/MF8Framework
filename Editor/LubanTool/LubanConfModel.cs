using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml.Linq;
using ICSharpCode.SharpZipLib.Zip;
using LitJson;

namespace F8Framework.LubanConfig.Editor
{
    [Serializable]
    public sealed class LubanGroupConfig
    {
        public List<string> Names = new List<string>();
        public bool Default = true;
    }

    [Serializable]
    public sealed class LubanSchemaFileConfig
    {
        public string FileName = string.Empty;
        public string Type = string.Empty;
    }

    [Serializable]
    public sealed class LubanTargetConfig
    {
        public string Name = string.Empty;
        public string Manager = "Tables";
        public List<string> Groups = new List<string>();
        public string TopModule = "cfg";
    }

    [Serializable]
    public sealed class LubanConfModel
    {
        public List<LubanGroupConfig> Groups = new List<LubanGroupConfig>();
        public List<LubanSchemaFileConfig> SchemaFiles = new List<LubanSchemaFileConfig>();
        public string DataDir = "Datas";
        public List<LubanTargetConfig> Targets = new List<LubanTargetConfig>();
        public List<string> XArgs = new List<string>();

        private JsonData _extraTopLevelFields;

        public static LubanConfModel CreateDefault()
        {
            return new LubanConfModel
            {
                Groups = new List<LubanGroupConfig>
                {
                    new LubanGroupConfig { Names = new List<string> { "c" }, Default = true },
                    new LubanGroupConfig { Names = new List<string> { "s" }, Default = true },
                    new LubanGroupConfig { Names = new List<string> { "e" }, Default = true },
                },
                SchemaFiles = new List<LubanSchemaFileConfig>
                {
                    new LubanSchemaFileConfig { FileName = "Defines", Type = string.Empty },
                    new LubanSchemaFileConfig { FileName = "Datas/__tables__.xlsx", Type = "table" },
                    new LubanSchemaFileConfig { FileName = "Datas/__beans__.xlsx", Type = "bean" },
                    new LubanSchemaFileConfig { FileName = "Datas/__enums__.xlsx", Type = "enum" },
                },
                DataDir = "Datas",
                Targets = new List<LubanTargetConfig>
                {
                    new LubanTargetConfig { Name = "server", Manager = "Tables", Groups = new List<string> { "s" }, TopModule = "cfg" },
                    new LubanTargetConfig { Name = "client", Manager = "Tables", Groups = new List<string> { "c" }, TopModule = "cfg" },
                    new LubanTargetConfig { Name = "all", Manager = "Tables", Groups = new List<string> { "c", "s", "e" }, TopModule = "cfg" },
                },
                XArgs = new List<string>
                {
                    "parser.enable_nested_struct=true",
                    "parser.struct_bracket={}",
                    "parser.array_bracket=[]",
                    "parser.field_sep=,",
                    "parser.kv_sep==",
                    "parser.allow_empty_struct=true",
                },
            };
        }

        public static LubanConfModel LoadFromFile(string confPath)
        {
            if (string.IsNullOrWhiteSpace(confPath) || !File.Exists(confPath))
            {
                return null;
            }

            string json = File.ReadAllText(confPath, Encoding.UTF8);
            return Parse(json);
        }

        public static LubanConfModel Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new LubanConfModel();
            }

            JsonData root = JsonMapper.ToObject(json);
            if (root == null || !root.IsObject)
            {
                throw new InvalidDataException("luban.conf 根节点必须是 JSON 对象。");
            }

            LubanConfModel model = new LubanConfModel();
            if (HasKey(root, "groups") && root["groups"].IsArray)
            {
                JsonData arr = root["groups"];
                for (int i = 0; i < arr.Count; i++)
                {
                    JsonData item = arr[i];
                    LubanGroupConfig group = new LubanGroupConfig
                    {
                        Default = ReadBool(item, "default", true),
                    };
                    if (HasKey(item, "names") && item["names"].IsArray)
                    {
                        for (int j = 0; j < item["names"].Count; j++)
                        {
                            group.Names.Add(item["names"][j]?.ToString() ?? string.Empty);
                        }
                    }

                    model.Groups.Add(group);
                }
            }

            if (HasKey(root, "schemaFiles") && root["schemaFiles"].IsArray)
            {
                JsonData arr = root["schemaFiles"];
                for (int i = 0; i < arr.Count; i++)
                {
                    JsonData item = arr[i];
                    model.SchemaFiles.Add(new LubanSchemaFileConfig
                    {
                        FileName = ReadString(item, "fileName"),
                        Type = ReadString(item, "type"),
                    });
                }
            }

            model.DataDir = ReadString(root, "dataDir");

            if (HasKey(root, "targets") && root["targets"].IsArray)
            {
                JsonData arr = root["targets"];
                for (int i = 0; i < arr.Count; i++)
                {
                    JsonData item = arr[i];
                    LubanTargetConfig target = new LubanTargetConfig
                    {
                        Name = ReadString(item, "name"),
                        Manager = ReadString(item, "manager"),
                        TopModule = ReadString(item, "topModule"),
                    };
                    if (HasKey(item, "groups") && item["groups"].IsArray)
                    {
                        for (int j = 0; j < item["groups"].Count; j++)
                        {
                            target.Groups.Add(item["groups"][j]?.ToString() ?? string.Empty);
                        }
                    }

                    model.Targets.Add(target);
                }
            }

            if (HasKey(root, "xargs") && root["xargs"].IsArray)
            {
                JsonData arr = root["xargs"];
                for (int i = 0; i < arr.Count; i++)
                {
                    model.XArgs.Add(arr[i]?.ToString() ?? string.Empty);
                }
            }

            JsonData extras = new JsonData();
            extras.SetJsonType(JsonType.Object);
            foreach (string key in root.Keys)
            {
                if (key == "groups" || key == "schemaFiles" || key == "dataDir" || key == "targets" || key == "xargs")
                {
                    continue;
                }

                extras[key] = root[key];
            }

            model._extraTopLevelFields = extras;
            return model;
        }

        public string ToJson()
        {
            JsonData root = new JsonData();
            root.SetJsonType(JsonType.Object);

            JsonData groupsArr = new JsonData();
            groupsArr.SetJsonType(JsonType.Array);
            foreach (LubanGroupConfig group in Groups)
            {
                JsonData gObj = new JsonData();
                JsonData namesArr = new JsonData();
                namesArr.SetJsonType(JsonType.Array);
                foreach (string n in group.Names)
                {
                    if (!string.IsNullOrWhiteSpace(n))
                    {
                        namesArr.Add(n.Trim());
                    }
                }

                gObj["names"] = namesArr;
                gObj["default"] = group.Default;
                groupsArr.Add(gObj);
            }
            root["groups"] = groupsArr;

            JsonData schemaArr = new JsonData();
            schemaArr.SetJsonType(JsonType.Array);
            foreach (LubanSchemaFileConfig schema in SchemaFiles)
            {
                JsonData sObj = new JsonData();
                sObj["fileName"] = schema.FileName ?? string.Empty;
                sObj["type"] = schema.Type ?? string.Empty;
                schemaArr.Add(sObj);
            }
            root["schemaFiles"] = schemaArr;

            root["dataDir"] = DataDir ?? string.Empty;

            JsonData targetsArr = new JsonData();
            targetsArr.SetJsonType(JsonType.Array);
            foreach (LubanTargetConfig target in Targets)
            {
                JsonData tObj = new JsonData();
                tObj["name"] = target.Name ?? string.Empty;
                tObj["manager"] = target.Manager ?? string.Empty;
                JsonData tgArr = new JsonData();
                tgArr.SetJsonType(JsonType.Array);
                foreach (string g in target.Groups)
                {
                    if (!string.IsNullOrWhiteSpace(g))
                    {
                        tgArr.Add(g.Trim());
                    }
                }

                tObj["groups"] = tgArr;
                tObj["topModule"] = target.TopModule ?? string.Empty;
                targetsArr.Add(tObj);
            }
            root["targets"] = targetsArr;

            if (XArgs.Count > 0)
            {
                JsonData xargsArr = new JsonData();
                xargsArr.SetJsonType(JsonType.Array);
                foreach (string arg in XArgs)
                {
                    if (!string.IsNullOrWhiteSpace(arg))
                    {
                        xargsArr.Add(arg.Trim());
                    }
                }

                root["xargs"] = xargsArr;
            }

            if (_extraTopLevelFields != null && _extraTopLevelFields.IsObject)
            {
                foreach (string key in _extraTopLevelFields.Keys)
                {
                    root[key] = _extraTopLevelFields[key];
                }
            }

            StringBuilder sb = new StringBuilder();
            JsonWriter writer = new JsonWriter(sb)
            {
                PrettyPrint = true,
                IndentValue = 2,
            };
            root.ToJson(writer);
            return sb.ToString();
        }

        public void SaveToFile(string confPath)
        {
            string dir = Path.GetDirectoryName(confPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(confPath, ToJson() + Environment.NewLine, new UTF8Encoding(false));
        }

        public string ResolveDataDir(string confPath)
        {
            if (string.IsNullOrWhiteSpace(confPath))
            {
                return string.Empty;
            }

            string confDir = Path.GetDirectoryName(confPath) ?? string.Empty;
            string relative = string.IsNullOrWhiteSpace(DataDir) ? "Datas" : DataDir;
            return Path.GetFullPath(Path.Combine(confDir, relative)).Replace('\\', '/');
        }

        public LubanTargetConfig FindTarget(string targetName)
        {
            foreach (LubanTargetConfig target in Targets)
            {
                if (string.Equals(target.Name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return target;
                }
            }

            return null;
        }

        private static bool HasKey(JsonData obj, string key)
        {
            return obj != null && obj.IsObject && ((System.Collections.IDictionary)obj).Contains(key);
        }

        private static string ReadString(JsonData obj, string key)
        {
            return HasKey(obj, key) && obj[key] != null ? obj[key].ToString() : string.Empty;
        }

        private static bool ReadBool(JsonData obj, string key, bool fallback)
        {
            if (!HasKey(obj, key) || obj[key] == null)
            {
                return fallback;
            }

            return bool.TryParse(obj[key].ToString(), out bool result) ? result : fallback;
        }
    }

    public sealed class LubanTableDefinitionEntry
    {
        public string FullName;
        public string ValueType;
        public string Input;
        public string Index;
        public string Mode;
        public string Group;
        public string Comment;
        public string Output;
    }

    public static class LubanTablesWorkbookReader
    {
        public static List<LubanTableDefinitionEntry> ReadFromConf(string confPath, LubanConfModel conf)
        {
            List<LubanTableDefinitionEntry> entries = new List<LubanTableDefinitionEntry>();
            if (string.IsNullOrWhiteSpace(confPath) || conf == null)
            {
                return entries;
            }

            string confDir = Path.GetDirectoryName(confPath) ?? string.Empty;
            foreach (LubanSchemaFileConfig schema in conf.SchemaFiles)
            {
                if (!string.Equals(schema.Type, "table", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(schema.FileName))
                {
                    continue;
                }

                string fullPath = Path.GetFullPath(Path.Combine(confDir, schema.FileName));
                if (File.Exists(fullPath) &&
                    fullPath.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                {
                    entries.AddRange(ReadTablesXlsx(fullPath));
                }
            }

            return entries;
        }

        public static List<LubanTableDefinitionEntry> ReadTablesXlsx(string xlsxPath)
        {
            List<LubanTableDefinitionEntry> entries = new List<LubanTableDefinitionEntry>();
            if (!File.Exists(xlsxPath))
            {
                return entries;
            }

            using (FileStream fs = File.Open(xlsxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (ZipFile zip = new ZipFile(fs))
            {
                List<string> sharedStrings = ReadSharedStrings(zip);
                ZipEntry sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml");
                if (sheetEntry == null)
                {
                    return entries;
                }

                XDocument doc;
                using (Stream stream = zip.GetInputStream(sheetEntry))
                {
                    doc = XDocument.Load(stream);
                }

                XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                Dictionary<int, string> headerMap = new Dictionary<int, string>();
                foreach (XElement row in doc.Descendants(ns + "row"))
                {
                    Dictionary<int, string> cells = new Dictionary<int, string>();
                    foreach (XElement cell in row.Elements(ns + "c"))
                    {
                        int colIndex = ParseColumnIndex((string)cell.Attribute("r"));
                        if (colIndex < 0)
                        {
                            continue;
                        }

                        cells[colIndex] = ReadCellText(cell, ns, sharedStrings);
                    }

                    if (cells.Count == 0)
                    {
                        continue;
                    }

                    string firstCol = cells.TryGetValue(0, out string col0) ? col0.Trim() : string.Empty;
                    if (string.Equals(firstCol, "##var", StringComparison.OrdinalIgnoreCase))
                    {
                        headerMap.Clear();
                        foreach (KeyValuePair<int, string> pair in cells)
                        {
                            if (!string.IsNullOrWhiteSpace(pair.Value))
                            {
                                headerMap[pair.Key] = pair.Value.Trim();
                            }
                        }

                        continue;
                    }

                    if (firstCol.StartsWith("##", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (headerMap.Count == 0)
                    {
                        continue;
                    }

                    LubanTableDefinitionEntry entry = new LubanTableDefinitionEntry();
                    foreach (KeyValuePair<int, string> header in headerMap)
                    {
                        if (!cells.TryGetValue(header.Key, out string val))
                        {
                            continue;
                        }

                        val = val?.Trim() ?? string.Empty;
                        switch (header.Value)
                        {
                            case "full_name":
                                entry.FullName = val;
                                break;
                            case "value_type":
                                entry.ValueType = val;
                                break;
                            case "input":
                                entry.Input = val;
                                break;
                            case "index":
                                entry.Index = val;
                                break;
                            case "mode":
                                entry.Mode = val;
                                break;
                            case "group":
                                entry.Group = val;
                                break;
                            case "comment":
                                entry.Comment = val;
                                break;
                            case "output":
                                entry.Output = val;
                                break;
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(entry.FullName))
                    {
                        entries.Add(entry);
                    }
                }
            }

            return entries;
        }

        private static List<string> ReadSharedStrings(ZipFile zip)
        {
            List<string> results = new List<string>();
            ZipEntry entry = zip.GetEntry("xl/sharedStrings.xml");
            if (entry == null)
            {
                return results;
            }

            XDocument doc;
            using (Stream stream = zip.GetInputStream(entry))
            {
                doc = XDocument.Load(stream);
            }

            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            foreach (XElement si in doc.Descendants(ns + "si"))
            {
                StringBuilder sb = new StringBuilder();
                foreach (XElement t in si.Descendants(ns + "t"))
                {
                    sb.Append(t.Value);
                }

                results.Add(sb.ToString());
            }

            return results;
        }

        private static string ReadCellText(XElement cell, XNamespace ns, List<string> sharedStrings)
        {
            string type = (string)cell.Attribute("t");
            if (string.Equals(type, "inlineStr", StringComparison.Ordinal))
            {
                XElement isElem = cell.Element(ns + "is");
                if (isElem == null)
                {
                    return string.Empty;
                }

                StringBuilder sb = new StringBuilder();
                foreach (XElement t in isElem.Descendants(ns + "t"))
                {
                    sb.Append(t.Value);
                }

                return sb.ToString();
            }

            XElement vElem = cell.Element(ns + "v");
            if (vElem == null)
            {
                return string.Empty;
            }

            if (string.Equals(type, "s", StringComparison.Ordinal) &&
                int.TryParse(vElem.Value, out int index) &&
                index >= 0 && index < sharedStrings.Count)
            {
                return sharedStrings[index];
            }

            return vElem.Value ?? string.Empty;
        }

        private static int ParseColumnIndex(string cellRef)
        {
            if (string.IsNullOrEmpty(cellRef))
            {
                return -1;
            }

            int index = 0;
            for (int i = 0; i < cellRef.Length; i++)
            {
                char c = cellRef[i];
                if (c >= 'A' && c <= 'Z')
                {
                    index = index * 26 + (c - 'A' + 1);
                }
                else if (c >= 'a' && c <= 'z')
                {
                    index = index * 26 + (c - 'a' + 1);
                }
                else
                {
                    break;
                }
            }

            return index - 1;
        }
    }
}
