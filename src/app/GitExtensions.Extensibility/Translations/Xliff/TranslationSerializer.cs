using System.Xml;
using System.Xml.Serialization;

namespace GitExtensions.Extensibility.Translations.Xliff;

/// <summary>Serializes and deserialize a <see cref="TranslationFile"/>.</summary>
public static class TranslationSerializer
{
    public static void Serialize(TranslationFile translation, string path)
    {
        XmlWriterSettings xmlWriterSettings = new()
        {
            Indent = true
        };
        XmlSerializer serializer = new(typeof(TranslationFile));
        using XmlWriter xmlWriter = XmlWriter.Create(path, xmlWriterSettings);
        serializer.Serialize(xmlWriter, translation);
    }

    public static TranslationFile? Deserialize(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        XmlReaderSettings settings = new()
        {
            IgnoreComments = true,
        };

        using XmlReader reader = XmlReader.Create(path, settings);
        if (reader.MoveToContent() != XmlNodeType.Element || reader.Name != "xliff")
        {
            return null;
        }

        TranslationFile translation = new()
        {
            Version = reader.GetAttribute("version") ?? "1.0",
            GitExVersion = reader.GetAttribute("GitExVersion"),
        };

        if (reader.IsEmptyElement)
        {
            return translation;
        }

        reader.ReadStartElement();
        while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                if (reader.Name == "file")
                {
                    translation.TranslationCategories.Add(ReadCategory(reader));
                }
                else
                {
                    reader.Skip();
                }
            }
            else
            {
                reader.Read();
            }
        }

        return translation;

        static void ReadBody(XmlReader reader, TranslationBody body)
        {
            if (reader.IsEmptyElement)
            {
                reader.ReadStartElement();
                return;
            }

            reader.ReadStartElement();
            while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.Name == "trans-unit")
                    {
                        body.TranslationItems.Add(ReadItem(reader));
                    }
                    else
                    {
                        reader.Skip();
                    }
                }
                else
                {
                    reader.Read();
                }
            }

            if (reader.NodeType == XmlNodeType.EndElement)
            {
                reader.ReadEndElement();
            }
        }

        static TranslationCategory ReadCategory(XmlReader reader)
        {
            TranslationCategory category = new()
            {
                DataType = reader.GetAttribute("datatype") ?? "plaintext",
                Name = reader.GetAttribute("original"),
                SourceLanguage = reader.GetAttribute("source-language"),
                TargetLanguage = reader.GetAttribute("target-language"),
            };

            if (reader.IsEmptyElement)
            {
                reader.ReadStartElement();
                return category;
            }

            reader.ReadStartElement();
            while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.Name == "body")
                    {
                        ReadBody(reader, category.Body);
                    }
                    else
                    {
                        reader.Skip();
                    }
                }
                else
                {
                    reader.Read();
                }
            }

            if (reader.NodeType == XmlNodeType.EndElement)
            {
                reader.ReadEndElement();
            }

            return category;
        }

        static TranslationItem ReadItem(XmlReader reader)
        {
            TranslationItem item = new();
            string? id = reader.GetAttribute("id");
            if (id is not null)
            {
                item.Id = id;
            }

            if (reader.IsEmptyElement)
            {
                reader.ReadStartElement();
                return item;
            }

            reader.ReadStartElement();
            while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.Name == "source")
                    {
                        item.Source = reader.ReadElementContentAsString();
                    }
                    else if (reader.Name == "target")
                    {
                        item.Value = reader.ReadElementContentAsString();
                    }
                    else
                    {
                        reader.Skip();
                    }
                }
                else
                {
                    reader.Read();
                }
            }

            if (reader.NodeType == XmlNodeType.EndElement)
            {
                reader.ReadEndElement();
            }

            return item;
        }
    }
}
