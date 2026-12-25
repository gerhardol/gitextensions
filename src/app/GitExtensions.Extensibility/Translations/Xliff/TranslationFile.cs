using System.Xml.Serialization;

namespace GitExtensions.Extensibility.Translations.Xliff;

/// <summary>Provides a translation for a specific language.</summary>
[XmlRoot("xliff")]
public class TranslationFile : ITranslation
{
    private readonly Lock _lock = new();
    private Dictionary<string, TranslationCategory>? _categoriesByName;
    private int _indexedCount = -1;

    public TranslationFile()
    {
        Version = "1.0";
        TranslationCategories = [];
    }

    public TranslationFile(string sourceLanguage, string? targetLanguage)
        : this()
    {
        GitExVersion = "";
        SourceLanguage = sourceLanguage;
        TargetLanguage = targetLanguage;
    }

    [XmlAttribute("version")]
    public string Version { get; set; }

    [XmlAttribute("GitExVersion")]
    public string? GitExVersion { get; set; }

    [XmlIgnore]
    public string? SourceLanguage { get; set; }

    [XmlIgnore]
    public string? TargetLanguage { get; set; }

    [XmlElement(ElementName = "file")]
    public List<TranslationCategory> TranslationCategories { get; set; }

    public TranslationCategory FindOrAddTranslationCategory(string? translationCategory)
    {
        lock (_lock)
        {
            TranslationCategory? tc = GetTranslationCategoryUnlocked(translationCategory);
            if (tc is null)
            {
                tc = new TranslationCategory(translationCategory, SourceLanguage, TargetLanguage);
                AddTranslationCategoryUnlocked(tc);
            }

            return tc;
        }
    }

    public void AddTranslationCategory(TranslationCategory translationCategory)
    {
        lock (_lock)
        {
            AddTranslationCategoryUnlocked(translationCategory);
        }
    }

    public TranslationCategory? GetTranslationCategory(string? name)
    {
        if (name is null)
        {
            return null;
        }

        lock (_lock)
        {
            return GetTranslationCategoryUnlocked(name);
        }
    }

    private void AddTranslationCategoryUnlocked(TranslationCategory translationCategory)
    {
        if (string.IsNullOrEmpty(translationCategory.Name))
        {
            throw new InvalidOperationException("Cannot add translationCategory without name");
        }

        TranslationCategories.Add(translationCategory);
        if (_categoriesByName is not null && _indexedCount == TranslationCategories.Count - 1)
        {
            _categoriesByName.TryAdd(translationCategory.Name.TrimStart('_'), translationCategory);
            _indexedCount = TranslationCategories.Count;
        }
    }

    private TranslationCategory? GetTranslationCategoryUnlocked(string? name)
    {
        if (name is null)
        {
            return null;
        }

        if (_categoriesByName is null || _indexedCount != TranslationCategories.Count)
        {
            Dictionary<string, TranslationCategory> map = new(TranslationCategories.Count, StringComparer.Ordinal);
            foreach (TranslationCategory category in TranslationCategories)
            {
                if (category.Name is not null)
                {
                    map.TryAdd(category.Name.TrimStart('_'), category);
                }
            }

            _categoriesByName = map;
            _indexedCount = TranslationCategories.Count;
        }

        return _categoriesByName.GetValueOrDefault(name.TrimStart('_'));
    }

    public void Sort()
    {
        TranslationCategories.Sort();
        foreach (TranslationCategory tc in TranslationCategories)
        {
            tc.Body.TranslationItems.Sort();
        }
    }

    public void AddTranslationItem(string category, string item, string property, string neutralValue)
    {
        FindOrAddTranslationCategory(category).Body.AddTranslationItemIfNotExist(new TranslationItem(item, property, neutralValue));
    }

    public string? TranslateItem(string category, string item, string property, Func<string?> provideDefaultValue)
    {
        TranslationCategory tc = FindOrAddTranslationCategory(category);

        TranslationItem? ti = tc.Body.GetTranslationItem(item, property);

        if (ti is null)
        {
            // if an item is not translated, then store its default value
            // to be able to retrieve it later (eg. when to a caption
            // is added an additional information like 'Commit (<number of changes>)',
            // and then the caption needs to be refreshed)
            string? defaultValue = provideDefaultValue();
            tc.Body.AddTranslationItemIfNotExist(new TranslationItem(item, property, defaultValue));
            return defaultValue;
        }

        if (string.IsNullOrEmpty(ti.Value))
        {
            return ti.Source;
        }

        return ti.Value;
    }
}
