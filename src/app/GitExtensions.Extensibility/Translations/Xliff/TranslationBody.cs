using System.Xml.Serialization;

namespace GitExtensions.Extensibility.Translations.Xliff;

public class TranslationBody
{
    private readonly Lock _lock = new();
    private Dictionary<(string Name, string? Property), TranslationItem>? _itemsByKey;
    private int _indexedCount = -1;

    public TranslationBody()
    {
        TranslationItems = [];
    }

    [XmlElement(ElementName = "trans-unit")]
    public List<TranslationItem> TranslationItems { get; set; }

    public void AddTranslationItem(TranslationItem translationItem)
    {
        if (string.IsNullOrEmpty(translationItem.Name))
        {
            throw new InvalidOperationException($"Cannot add {nameof(TranslationItem)} without name");
        }

        lock (_lock)
        {
            AddItemUnlocked(translationItem);
        }
    }

    public void AddTranslationItemIfNotExist(TranslationItem translationItem)
    {
        if (string.IsNullOrEmpty(translationItem.Name))
        {
            throw new InvalidOperationException($"Cannot add {nameof(TranslationItem)} without name");
        }

        lock (_lock)
        {
            TranslationItem? ti = GetTranslationItemUnlocked(translationItem.Name, translationItem.Property);
            if (ti is null)
            {
                if (translationItem.Property == "ToolTipText")
                {
                    ti = GetTranslationItemUnlocked(translationItem.Name, "Text");
                    if (ti is null || translationItem.Source != ti.Source)
                    {
                        AddItemUnlocked(translationItem);
                    }
                }
                else
                {
                    AddItemUnlocked(translationItem);
                }
            }
            else
            {
                DebugHelpers.Assert(ti.Value == translationItem.Value, "ti.Value == translationItem.Value");
            }
        }
    }

    public TranslationItem? GetTranslationItem(string name, string? property)
    {
        lock (_lock)
        {
            return GetTranslationItemUnlocked(name, property);
        }
    }

    private void AddItemUnlocked(TranslationItem translationItem)
    {
        TranslationItems.Add(translationItem);
        if (_itemsByKey is not null && _indexedCount == TranslationItems.Count - 1 && translationItem.Name is not null)
        {
            _itemsByKey.TryAdd((translationItem.Name.TrimStart('_'), translationItem.Property), translationItem);
            _indexedCount = TranslationItems.Count;
        }
    }

    private TranslationItem? GetTranslationItemUnlocked(string name, string? property)
    {
        if (_itemsByKey is null || _indexedCount != TranslationItems.Count)
        {
            Dictionary<(string Name, string? Property), TranslationItem> map = new(TranslationItems.Count);
            foreach (TranslationItem item in TranslationItems)
            {
                if (item.Name is not null)
                {
                    map.TryAdd((item.Name.TrimStart('_'), item.Property), item);
                }
            }

            _itemsByKey = map;
            _indexedCount = TranslationItems.Count;
        }

        return _itemsByKey.GetValueOrDefault((name.TrimStart('_'), property));
    }
}
