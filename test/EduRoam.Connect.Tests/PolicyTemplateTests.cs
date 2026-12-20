using System.Xml.Linq;

using App.Settings;

using Xunit;

namespace EduRoam.Connect.Tests;

/// <summary>
/// The administrative templates (policy/*.admx and the texts in policy/&lt;language&gt;/*.adml) are what an
/// administrator sees in Group Policy and Intune. They are written by hand, next to the code that reads
/// the settings: these tests fail when the two no longer say the same.
/// </summary>
public class PolicyTemplateTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions";

    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Policy");

    public static TheoryData<string> Applications => new() { "getgovroam", "geteduroam" };

    public static TheoryData<string, string> Texts => new()
    {
        { "getgovroam", "en-US" }, { "getgovroam", "nl-NL" },
        { "geteduroam", "en-US" }, { "geteduroam", "nl-NL" }
    };

    private static XDocument Template(string application) => XDocument.Load(Path.Combine(Folder, application + ".admx"));

    private static XDocument TextsOf(string application, string language) => XDocument.Load(Path.Combine(Folder, language, application + ".adml"));

    /// <summary>
    /// The registry values a policy writes: its own, and those of its elements
    /// </summary>
    private static IEnumerable<string> ValueNames(XElement policy) =>
        policy.DescendantsAndSelf()
            .Select(element => element.Attribute("valueName")?.Value)
            .Where(name => name != null)
            .Select(name => name!);

    [Theory]
    [MemberData(nameof(Applications))]
    public void The_template_offers_exactly_the_settings_the_application_reads(string application)
    {
        var offered = Template(application).Descendants(Ns + "policy").SelectMany(ValueNames).OrderBy(name => name).ToArray();

        Assert.Equal(PolicyNames.All.OrderBy(name => name).ToArray(), offered);
    }

    [Theory]
    [MemberData(nameof(Applications))]
    public void Every_setting_is_written_to_the_key_of_the_application(string application)
    {
        foreach (var policy in Template(application).Descendants(Ns + "policy"))
        {
            Assert.Equal($@"Software\Policies\{application}", policy.Attribute("key")?.Value);
            Assert.DoesNotContain(policy.Descendants(), element => element.Attribute("key") != null);
        }
    }

    [Theory]
    [MemberData(nameof(Applications))]
    public void A_setting_that_is_only_read_for_the_computer_is_only_offered_for_the_computer(string application)
    {
        foreach (var policy in Template(application).Descendants(Ns + "policy"))
        {
            var machineOnly = ValueNames(policy).Any(name => PolicyNames.MachineOnly.Contains(name));

            Assert.Equal(machineOnly ? "Machine" : "Both", policy.Attribute("class")?.Value);
        }
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void Every_text_and_presentation_of_the_template_exists_in_the_language(string application, string language)
    {
        var template = Template(application);
        var texts = TextsOf(application, language);

        var strings = texts.Descendants(Ns + "string").Select(element => element.Attribute("id")!.Value).ToHashSet();
        var presentations = texts.Descendants(Ns + "presentation").Select(element => element.Attribute("id")!.Value).ToHashSet();

        var references = template.Descendants().Attributes().Select(attribute => attribute.Value).ToArray();

        foreach (var reference in references.Where(value => value.StartsWith("$(string.")))
        {
            Assert.Contains(reference.Substring(9).TrimEnd(')'), strings);
        }

        foreach (var reference in references.Where(value => value.StartsWith("$(presentation.")))
        {
            Assert.Contains(reference.Substring(15).TrimEnd(')'), presentations);
        }

        // An element of a policy can only be filled in when the presentation has a control for it
        foreach (var policy in template.Descendants(Ns + "policy"))
        {
            var elements = policy.Element(Ns + "elements")?.Elements().Select(element => element.Attribute("id")!.Value).ToArray() ?? [];
            if (elements.Length == 0)
            {
                continue;
            }

            var presentation = texts.Descendants(Ns + "presentation").Single(element => element.Attribute("id")!.Value == policy.Attribute("name")!.Value);
            var controls = presentation.Elements().Select(element => element.Attribute("refId")?.Value).ToArray();

            Assert.Equal(elements.OrderBy(id => id), controls.OrderBy(id => id));
        }
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void The_texts_belong_to_the_revision_of_the_template(string application, string language)
    {
        var template = Template(application).Root!;
        var texts = TextsOf(application, language).Root!;

        Assert.Equal(template.Attribute("revision")?.Value, texts.Attribute("revision")?.Value);
        Assert.Equal(template.Attribute("revision")?.Value, template.Element(Ns + "resources")?.Attribute("minRequiredRevision")?.Value);
    }

    [Theory]
    [MemberData(nameof(Applications))]
    public void Both_languages_have_the_same_texts(string application)
    {
        static string[] Ids(XDocument texts) => texts.Descendants(Ns + "string").Select(element => element.Attribute("id")!.Value).OrderBy(id => id).ToArray();

        Assert.Equal(Ids(TextsOf(application, "en-US")), Ids(TextsOf(application, "nl-NL")));
    }

    [Fact]
    public void Both_applications_offer_the_same_settings()
    {
        static string[] Names(XDocument template) => template.Descendants(Ns + "policy").Select(policy => policy.Attribute("name")!.Value).ToArray();

        Assert.Equal(Names(Template("getgovroam")), Names(Template("geteduroam")));
    }
}
