using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Xml;
using GitCommands;

namespace GitUI;

/// <summary>
///   Stores the state and position of a single window.
/// </summary>
[DebuggerDisplay("Name={Name} Rect={Rect} DeviceDpi={DeviceDpi} State={State}")]
public class WindowPosition
{
    protected WindowPosition()
    {
        DeviceDpi = 96;
    }

    public WindowPosition(Rectangle rect, int deviceDpi, FormWindowState state, string name)
    {
        Rect = rect;
        DeviceDpi = deviceDpi;
        State = state;
        Name = name;
    }

    public Rectangle Rect { get; set; }
    [DefaultValue(96)]
    public int DeviceDpi { get; set; }
    public FormWindowState State { get; set; }
    public string? Name { get; set; }
}

public class WindowPositionList
{
    private static readonly string ConfigFilePath = Path.Join(AppSettings.LocalApplicationDataPath.Value!, "WindowPositions.xml");

    public List<WindowPosition> WindowPositions { get; set; } = [];

    protected WindowPositionList()
    {
    }

    public WindowPosition? Get(string name)
    {
        return WindowPositions.FirstOrDefault(r => r.Name == name);
    }

    public void AddOrUpdate(WindowPosition pos)
    {
        WindowPositions.RemoveAll(r => r.Name == pos.Name);
        WindowPositions.Add(pos);
    }

    public static WindowPositionList? Load()
    {
        return LoadFrom(ConfigFilePath);
    }

    public void Save()
    {
        SaveTo(ConfigFilePath);
    }

    private static WindowPositionList LoadFrom(string path)
    {
        WindowPositionList list = new();
        if (!File.Exists(path))
        {
            return list;
        }

        try
        {
            using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true });

            if (reader.MoveToContent() != XmlNodeType.Element || reader.Name != nameof(WindowPositionList))
            {
                return list;
            }

            reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element && reader.Name == nameof(WindowPosition))
                {
                    list.WindowPositions.Add(ReadWindowPosition(reader));
                }
                else
                {
                    reader.Read();
                }
            }
        }
        catch
        {
            return new WindowPositionList();
        }

        return list;

        static int ReadInt(XmlReader reader)
            => int.TryParse(reader.ReadElementContentAsString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;

        static Rectangle ReadRect(XmlReader reader)
        {
            int x = 0;
            int y = 0;
            int width = 0;
            int height = 0;

            if (reader.IsEmptyElement)
            {
                reader.ReadStartElement();
                return new Rectangle(x, y, width, height);
            }

            int depth = reader.Depth;
            reader.ReadStartElement();
            while (reader.Depth > depth && !reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    switch (reader.Name)
                    {
                        case nameof(Rectangle.Location):
                        case nameof(Rectangle.Size):
                            reader.Read();
                            break;
                        case nameof(Rectangle.X):
                            x = ReadInt(reader);
                            break;
                        case nameof(Rectangle.Y):
                            y = ReadInt(reader);
                            break;
                        case nameof(Rectangle.Width):
                            width = ReadInt(reader);
                            break;
                        case nameof(Rectangle.Height):
                            height = ReadInt(reader);
                            break;
                        default:
                            reader.Skip();
                            break;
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

            return new Rectangle(x, y, width, height);
        }

        static WindowPosition ReadWindowPosition(XmlReader reader)
        {
            Rectangle rect = Rectangle.Empty;
            int deviceDpi = 96;
            FormWindowState state = FormWindowState.Normal;
            string name = "";

            if (reader.IsEmptyElement)
            {
                reader.ReadStartElement();
                return new WindowPosition(rect, deviceDpi, state, name);
            }

            int depth = reader.Depth;
            reader.ReadStartElement();
            while (reader.Depth > depth && !reader.EOF)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    switch (reader.Name)
                    {
                        case nameof(WindowPosition.Rect):
                            rect = ReadRect(reader);
                            break;
                        case nameof(WindowPosition.DeviceDpi):
                            deviceDpi = ReadInt(reader);
                            break;
                        case nameof(WindowPosition.State):
                            _ = Enum.TryParse(reader.ReadElementContentAsString(), out state);
                            break;
                        case nameof(WindowPosition.Name):
                            name = reader.ReadElementContentAsString();
                            break;
                        default:
                            reader.Skip();
                            break;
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

            return new WindowPosition(rect, deviceDpi, state, name);
        }
    }

    private void SaveTo(string path)
    {
        using FileStream stream = File.Open(path, FileMode.Create, FileAccess.Write);
        using XmlWriter writer = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true });

        writer.WriteStartDocument();
        writer.WriteStartElement(nameof(WindowPositionList));
        writer.WriteStartElement(nameof(WindowPositions));

        foreach (WindowPosition pos in WindowPositions)
        {
            writer.WriteStartElement(nameof(WindowPosition));

            writer.WriteStartElement(nameof(WindowPosition.Rect));
            writer.WriteStartElement(nameof(Rectangle.Location));
            writer.WriteElementString(nameof(Rectangle.X), pos.Rect.X.ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString(nameof(Rectangle.Y), pos.Rect.Y.ToString(CultureInfo.InvariantCulture));
            writer.WriteEndElement();
            writer.WriteStartElement(nameof(Rectangle.Size));
            writer.WriteElementString(nameof(Rectangle.Width), pos.Rect.Width.ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString(nameof(Rectangle.Height), pos.Rect.Height.ToString(CultureInfo.InvariantCulture));
            writer.WriteEndElement();
            writer.WriteElementString(nameof(Rectangle.X), pos.Rect.X.ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString(nameof(Rectangle.Y), pos.Rect.Y.ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString(nameof(Rectangle.Width), pos.Rect.Width.ToString(CultureInfo.InvariantCulture));
            writer.WriteElementString(nameof(Rectangle.Height), pos.Rect.Height.ToString(CultureInfo.InvariantCulture));
            writer.WriteEndElement();

            if (pos.DeviceDpi != 96)
            {
                writer.WriteElementString(nameof(WindowPosition.DeviceDpi), pos.DeviceDpi.ToString(CultureInfo.InvariantCulture));
            }

            writer.WriteElementString(nameof(WindowPosition.State), pos.State.ToString());
            if (pos.Name is not null)
            {
                writer.WriteElementString(nameof(WindowPosition.Name), pos.Name);
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndDocument();
    }

    internal TestAccessor GetTestAccessor() => new(this);

    internal readonly struct TestAccessor(WindowPositionList list)
    {
        public static WindowPositionList LoadFrom(string path) => WindowPositionList.LoadFrom(path);

        public void SaveTo(string path) => list.SaveTo(path);
    }
}
