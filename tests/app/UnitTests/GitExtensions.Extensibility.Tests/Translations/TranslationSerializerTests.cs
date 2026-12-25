using GitExtensions.Extensibility.Translations;
using GitExtensions.Extensibility.Translations.Xliff;

namespace GitExtUtilsTests.Translations;

public sealed class TranslationSerializerTests
{
    [Test]
    public void Deserialize_should_roundtrip_serialized_translation()
    {
        TranslationFile original = new("en", "de")
        {
            GitExVersion = "6.0.0",
        };
        TranslationCategory cat1 = new("FormBrowse", "en", "de");
        cat1.Body.AddTranslationItem(new TranslationItem("$this", "Text", "Git Extensions", "Git Extensions DE"));
        cat1.Body.AddTranslationItem(new TranslationItem("btnOk", "Text", "Line 1\nLine 2 & <tag>", ""));
        cat1.Body.AddTranslationItem(new TranslationItem("lblSpace", "Text", "   ", null));
        original.AddTranslationCategory(cat1);

        TranslationCategory cat2 = new("_LeadingUnderscore", "en", "de");
        cat2.Body.AddTranslationItem(new TranslationItem("_item", "ToolTipText", "Tip", "Hinweis"));
        original.AddTranslationCategory(cat2);

        string tempFile = Path.Combine(Path.GetTempPath(), $"ge_translation_test_{Guid.NewGuid():N}.xlf");
        try
        {
            TranslationSerializer.Serialize(original, tempFile);

            TranslationFile? loaded = TranslationSerializer.Deserialize(tempFile);

            loaded.Should().NotBeNull();
            loaded!.Version.Should().Be("1.0");
            loaded.GitExVersion.Should().Be("6.0.0");
            loaded.TranslationCategories.Should().HaveCount(2);

            TranslationCategory? loadedCat1 = loaded.GetTranslationCategory("FormBrowse");
            loadedCat1.Should().NotBeNull();
            loadedCat1!.SourceLanguage.Should().Be("en");
            loadedCat1.TargetLanguage.Should().Be("de");
            loadedCat1.Body.TranslationItems.Should().HaveCount(3);

            TranslationItem? item1 = loadedCat1.Body.GetTranslationItem("$this", "Text");
            item1.Should().NotBeNull();
            item1!.Source.Should().Be("Git Extensions");
            item1.Value.Should().Be("Git Extensions DE");

            TranslationItem? item2 = loadedCat1.Body.GetTranslationItem("btnOk", "Text");
            item2.Should().NotBeNull();
            item2!.Source.Should().Be("Line 1\nLine 2 & <tag>");
            item2.Value.Should().Be("");

            TranslationItem? item3 = loadedCat1.Body.GetTranslationItem("lblSpace", "Text");
            item3.Should().NotBeNull();
            item3!.Source.Should().Be("   ");
            item3.Value.Should().BeNull();

            TranslationCategory? loadedCat2 = loaded.GetTranslationCategory("LeadingUnderscore");
            loadedCat2.Should().NotBeNull();
            loadedCat2!.Body.GetTranslationItem("item", "ToolTipText")!.Value.Should().Be("Hinweis");
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Test]
    public void TranslationFile_and_TranslationBody_should_find_items_added_after_lookup()
    {
        TranslationFile file = new("en", "fr");
        file.GetTranslationCategory("Missing").Should().BeNull();

        TranslationCategory cat = file.FindOrAddTranslationCategory("TestCat");
        file.GetTranslationCategory("TestCat").Should().BeSameAs(cat);
        file.GetTranslationCategory("_TestCat").Should().BeSameAs(cat);

        cat.Body.GetTranslationItem("lblA", "Text").Should().BeNull();
        cat.Body.AddTranslationItem(new TranslationItem("_lblA", "Text", "A", "A_fr"));
        cat.Body.GetTranslationItem("lblA", "Text")!.Value.Should().Be("A_fr");
    }

    [Test]
    public void TranslateItemsFromList_should_not_invoke_setter_when_value_is_unchanged()
    {
        TranslationFile file = new("en", "en");
        file.AddTranslationItem("Sample", "item", "Text", "Same");

        TrackingTarget target = new("Same");
        TranslationUtil.TranslateItemsFromList("Sample", file, [("item", target)]);

        target.SetCount.Should().Be(0);

        TranslationFile changed = new("en", "de");
        TranslationCategory cat = changed.FindOrAddTranslationCategory("Sample");
        cat.Body.AddTranslationItem(new TranslationItem("item", "Text", "Same", "Anders"));

        TranslationUtil.TranslateItemsFromList("Sample", changed, [("item", target)]);

        target.Text.Should().Be("Anders");
        target.SetCount.Should().Be(1);
    }

    private sealed class TrackingTarget(string initialText)
    {
        private string _text = initialText;

        public int SetCount { get; private set; }

        public string Text
        {
            get => _text;
            set
            {
                _text = value;
                SetCount++;
            }
        }
    }
}
