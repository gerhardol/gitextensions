using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace GitExtensions.Extensibility.Translations.Xliff;

public static class TranslationUtil
{
    private const BindingFlags _propertyFlags
        = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static |
          BindingFlags.NonPublic | BindingFlags.SetProperty;
    private const BindingFlags _fieldFlags
        = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static |
          BindingFlags.NonPublic | BindingFlags.SetField;

    // Every control and property is inspected on translation; caching reflection metadata avoids repeated lookups.
    // Concurrent, because plugins are translated on a background thread.
    private static readonly ConcurrentDictionary<Type, FieldInfo[]> _fieldsByType = [];
    private static readonly ConcurrentDictionary<Type, TranslatableProperties> _translatablePropertiesByType = [];

    private static readonly HashSet<string> _processedAssemblies = [];

    private static readonly string[] _translatableItemInComponentNames =
    [
        "AccessibleDescription",
        "AccessibleName",
        "Caption",
        "Text",
        "ToolTipText",
        "Title"
    ];

    private static readonly string[] _defaultBoxItemsPropertyNames = ["Items"];

    private readonly record struct TranslatableProperties(
        PropertyInfo[] StringProperties,
        PropertyInfo? ItemsProperty,
        bool IsDataGridViewColumn);

    private static TranslatableProperties GetTranslatableProperties(Type type)
    {
        return _translatablePropertiesByType.GetOrAdd(type, static t =>
        {
            if (typeof(DataGridViewColumn).IsAssignableFrom(t))
            {
                PropertyInfo? headerText = t.GetProperty("HeaderText", _fieldFlags);
                return new TranslatableProperties(
                    headerText is not null ? [headerText] : [],
                    ItemsProperty: null,
                    IsDataGridViewColumn: true);
            }

            string[]? attrProperties = t.GetCustomAttribute<LocalizablePropertiesAttribute>()?.TranslatableProperties;
            string[] componentNames = attrProperties ?? _translatableItemInComponentNames;
            bool isBox = typeof(ComboBox).IsAssignableFrom(t) || typeof(ListBox).IsAssignableFrom(t);
            string[]? boxNames = isBox ? (attrProperties ?? _defaultBoxItemsPropertyNames) : null;

            List<PropertyInfo>? stringProps = null;
            PropertyInfo? itemsProp = null;

            foreach (PropertyInfo property in t.GetProperties(_fieldFlags))
            {
                if (property.PropertyType == typeof(string) && componentNames.Contains(property.Name, StringComparer.Ordinal))
                {
                    stringProps ??= [];
                    stringProps.Add(property);
                }
                else if (isBox && itemsProp is null && boxNames!.Contains(property.Name, StringComparer.Ordinal) && typeof(IList).IsAssignableFrom(property.PropertyType))
                {
                    itemsProp = property;
                }
            }

            return new TranslatableProperties(
                stringProps is not null ? [.. stringProps] : [],
                itemsProp,
                IsDataGridViewColumn: false);
        });
    }

    private static readonly string[] UnTranslatableDLLs =
    [
        "mscorlib",
        "Microsoft",
        "Presentation",
        "WindowsBase",
        "ICSharpCode",
        "access",
        "SMDiag",
        "System",
        "vshost",
        "RestSharp",
        "EnvDTE",
        "Newtonsoft",
        "ConEmuWinForms",
        "TranslationApp",
        "netstandard",
    ];

    private static bool AllowTranslateProperty([NotNullWhen(returnValue: true)] string? text)
    {
        if (text is null)
        {
            return false;
        }

        return text.Any(char.IsLetter);
    }

    public static IEnumerable<(string Name, object Item)> GetObjFields(object obj, string? objName)
    {
        if (objName is not null)
        {
            yield return (objName, obj);
        }

        FieldInfo[] fields = _fieldsByType.GetOrAdd(
            obj.GetType(),
            static type => [.. type.GetFields(_fieldFlags).Where(static f => !(f.IsPublic && !f.IsInitOnly))]);

        foreach (FieldInfo field in fields)
        {
            yield return (field.Name, field.GetValue(obj)!);
        }
    }

    public static void AddTranslationItem(string category, object obj, string propName, ITranslation translation)
    {
        PropertyInfo? property = obj?.GetType().GetProperty(propName, _propertyFlags);

        if (property?.GetValue(obj, null) is string value && AllowTranslateProperty(value))
        {
            translation.AddTranslationItem(category, propName, "Text", value);
        }
    }

    public static void AddTranslationItemsFromFields(string category, object obj, ITranslation translation)
    {
        if (obj is null)
        {
            return;
        }

        AddTranslationItemsFromList(category, translation, GetObjFields(obj, "$this"));
    }

    public static void AddTranslationItemsFromList(string category, ITranslation translation, IEnumerable<(string Name, object Item)> items)
    {
        foreach ((string itemName, object itemObj) in items)
        {
            if (itemObj is ToolTip tooltip)
            {
                string toolTipTitle = tooltip.ToolTipTitle;

                if (!string.IsNullOrEmpty(toolTipTitle))
                {
                    translation.AddTranslationItem(category, itemName, "ToolTipTitle", toolTipTitle);
                }

                foreach ((string itemNameForTooltip, object itemObjForTooltip) in items)
                {
                    if (itemObjForTooltip is Control control)
                    {
                        string? tooltipString = tooltip.GetToolTip(control);
                        if (!string.IsNullOrEmpty(tooltipString))
                        {
                            // Will add an entry in the xlf file with id `NameOfControl.NameOfTooltipControl` ex: "PushToRemote.toolTip1"
                            translation.AddTranslationItem(category, itemNameForTooltip, itemName, tooltipString);
                        }
                    }
                }

                continue;
            }

            if (itemObj is null || itemName.StartsWith("_NO_TRANSLATE_", StringComparison.Ordinal))
            {
                continue;
            }

            TranslatableProperties properties = GetTranslatableProperties(itemObj.GetType());
            if (properties.IsDataGridViewColumn && itemObj is DataGridViewColumn { Visible: false })
            {
                continue;
            }

            foreach (PropertyInfo property in properties.StringProperties)
            {
                if (property.GetValue(itemObj, null) is string valueStr && AllowTranslateProperty(valueStr))
                {
                    translation.AddTranslationItem(category, itemName, property.Name, valueStr);
                }
            }

            if (properties.ItemsProperty is not null
                && properties.ItemsProperty.GetValue(itemObj, null) is IList { Count: > 0 } listItems)
            {
                for (int index = 0; index < listItems.Count; index++)
                {
                    string? listItem = listItems[index] as string;

                    if (AllowTranslateProperty(listItem))
                    {
                        translation.AddTranslationItem(category, itemName, "Item" + index, listItem);
                    }
                }
            }
        }
    }

    public static void TranslateItemsFromList(string category, ITranslation translation, IEnumerable<(string Name, object Item)> items)
    {
        foreach ((string itemName, object itemObj) in items)
        {
            // If a user control is being translated through its host control (e.g. FilterToolBar is hosted on FormBrowse,
            // and its translations are recorded under 'FormBrowse' node) then the host's "$this.Text" will be applied to
            // the user control's "Text" property as well.
            // Which is obviously incorrect, so skip any "$this" for types other than the host's type.
            if (itemName == "$this" && itemObj.GetType().Name != category)
            {
                Debug.WriteLine($"TRANSLATION: [{category}]: Skip '$this' for {itemObj.GetType().Name}");
                continue;
            }

            if (itemObj is ToolTip tooltip)
            {
                static string? ProvideDefaultValue() => null;

                string? toolTipTitle = translation.TranslateItem(category, itemName, "ToolTipTitle", ProvideDefaultValue);

                if (!string.IsNullOrEmpty(toolTipTitle))
                {
                    tooltip.ToolTipTitle = toolTipTitle;
                }

                foreach ((string itemNameForTooltip, object itemObjForTooltip) in items)
                {
                    if (itemObjForTooltip is Control control)
                    {
                        string? tooltipString = translation.TranslateItem(category, itemNameForTooltip, itemName, ProvideDefaultValue);

                        if (!string.IsNullOrEmpty(tooltipString))
                        {
                            tooltip.SetToolTip(control, tooltipString);
                        }
                    }
                }

                continue;
            }

            if (itemObj is null || itemName.StartsWith("_NO_TRANSLATE_", StringComparison.Ordinal))
            {
                continue;
            }

            TranslatableProperties properties = GetTranslatableProperties(itemObj.GetType());
            if (properties.IsDataGridViewColumn && itemObj is DataGridViewColumn { Visible: false })
            {
                continue;
            }

            foreach (PropertyInfo property in properties.StringProperties)
            {
                PropertyInfo prop = property; // copy for lambda
                string ProvideDefaultValue() => (string)prop.GetValue(itemObj, null)!;
                string? value = translation.TranslateItem(category, itemName, prop.Name, ProvideDefaultValue);

                if (!string.IsNullOrEmpty(value))
                {
                    SetStringPropertyIfChanged(prop, itemObj, value);
                }
                else if (prop.Name == "ToolTipText" &&
                         !string.IsNullOrEmpty((string?)prop.GetValue(itemObj, null)))
                {
                    value = translation.TranslateItem(category, itemName, "Text", ProvideDefaultValue);
                    if (!string.IsNullOrEmpty(value))
                    {
                        SetStringPropertyIfChanged(prop, itemObj, value);
                    }
                }
            }

            if (properties.ItemsProperty is not null
                && properties.ItemsProperty.Name == "Items"
                && properties.ItemsProperty.GetValue(itemObj, null) is IList { Count: > 0 } list)
            {
                for (int index = 0; index < list.Count; index++)
                {
                    if (list[index] is string listValue)
                    {
                        string ProvideDefaultValue() => listValue;
                        string? value = translation.TranslateItem(category, itemName, "Item" + index, ProvideDefaultValue);

                        if (!string.IsNullOrEmpty(value) && !string.Equals(listValue, value, StringComparison.Ordinal))
                        {
                            list[index] = value;
                        }
                    }
                }
            }
        }

        return;

        static void SetStringPropertyIfChanged(PropertyInfo property, object target, string value)
        {
            if (!property.CanWrite)
            {
                return;
            }

            if (property.CanRead && string.Equals((string?)property.GetValue(target, null), value, StringComparison.Ordinal))
            {
                return;
            }

            property.SetValue(target, value, null);
        }
    }

    public static void TranslateProperty(string category, object obj, string propName, ITranslation translation)
    {
        PropertyInfo? property = obj?.GetType().GetProperty(propName, _propertyFlags);

        if (property is null)
        {
            return;
        }

        string? value = translation.TranslateItem(category, propName, "Text", ProvideDefaultValue);

        if (!string.IsNullOrEmpty(value) && property.CanWrite)
        {
            property.SetValue(obj, value, null);
        }

        static string ProvideDefaultValue() => "";
    }

    public static void TranslateItemsFromFields(string category, object obj, ITranslation translation)
    {
        if (obj is null)
        {
            return;
        }

        TranslateItemsFromList(category, translation, GetObjFields(obj, "$this"));
    }

    /// <summary>true if the specified <see cref="Assembly"/> may be translatable.</summary>
    private static bool IsTranslatable(this Assembly assembly)
    {
        bool isInvalid = UnTranslatableDLLs.Any(
            asm => assembly.FullName!.StartsWith(asm, StringComparison.OrdinalIgnoreCase));

        return !isInvalid;
    }

    public static Dictionary<string, List<Type>> GetTranslatableTypes()
    {
        Dictionary<string, List<Type>> dictionary = [];
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies().Where(p => !p.IsDynamic))
        {
            if (_processedAssemblies.Contains(assembly.FullName!))
            {
                continue;
            }

            _processedAssemblies.Add(assembly.FullName!);

            if (!assembly.IsTranslatable())
            {
                continue;
            }

            bool isPlugin = assembly.Location.ToPosixPath().Contains("/Plugins/", StringComparison.OrdinalIgnoreCase);
            string key = isPlugin ? ".Plugins" : "";

            if (!dictionary.TryGetValue(key, out List<Type>? list))
            {
                list = [];
                dictionary.Add(key, list);
            }

            foreach (Type type in GetLoadableTypes(assembly))
            {
                if (type.IsClass && typeof(ITranslate).IsAssignableFrom(type) && !type.IsAbstract)
                {
                    list.Add(type);
                }
            }
        }

        return dictionary;
    }

    public static object? CreateInstanceOfClass(Type type)
    {
        const BindingFlags constructorFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        object? obj = null;

        ConstructorInfo[] constructors = type.GetConstructors(constructorFlags);

        // try to find parameterless constructor first
        foreach (ConstructorInfo constructor in constructors)
        {
            if (constructor.GetParameters().Length == 0)
            {
                obj = Activator.CreateInstance(type, true);
            }
        }

        if (obj is null && constructors.Length != 0)
        {
            ConstructorInfo parameterConstructor = constructors[0];
            ParameterInfo[] parameters = parameterConstructor.GetParameters();
            obj = parameterConstructor.Invoke(new object[parameters.Length]);
        }

        return obj;
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            Console.WriteLine($"ERROR getting types of {assembly.Location}:");
            Console.WriteLine(e);
            Console.WriteLine("Processing the following types anyway:");
            foreach (Type? type in e.Types.Where(t => t != null)!)
            {
                Console.WriteLine(type?.FullName);
            }

            return e.Types.Where(t => t != null)!;
        }
    }

    private static readonly char PosixDirectorySeparatorChar = '/';
    private static readonly char NativeDirectorySeparatorChar = Path.DirectorySeparatorChar;

    /// <summary>
    ///  Replaces native path separator with POSIX path separator (/).
    /// </summary>
    [return: NotNullIfNotNull(nameof(path))]
    private static string? ToPosixPath(this string? path)
    {
        return path?.Replace(NativeDirectorySeparatorChar, PosixDirectorySeparatorChar);
    }
}
