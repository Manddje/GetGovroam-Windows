using EduRoam.Connect.Tasks;

using Xunit;

namespace EduRoam.Connect.Tests;

public class BundledEapConfigTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "bundled-" + Guid.NewGuid().ToString("N"));

    public BundledEapConfigTests()
    {
        Directory.CreateDirectory(this.directory);
    }

    public void Dispose()
    {
        Directory.Delete(this.directory, recursive: true);
    }

    private string Add(string name)
    {
        var path = Path.Combine(this.directory, name);
        File.WriteAllText(path, "<EAPIdentityProviderList />");
        return path;
    }

    [Fact]
    public void The_only_file_next_to_the_app_is_bundled()
    {
        var file = this.Add("organisation.eap-config");
        this.Add("readme.txt");

        Assert.Equal(file, EapConfigTask.FindBundledEapConfigFile(this.directory, []));
    }

    [Fact]
    public void Nothing_is_bundled_without_a_file()
    {
        Assert.Null(EapConfigTask.FindBundledEapConfigFile(this.directory, []));
    }

    [Fact]
    public void Several_files_are_not_bundled()
    {
        this.Add("first.eap-config");
        this.Add("second.eap-config");

        Assert.Null(EapConfigTask.FindBundledEapConfigFile(this.directory, []));
    }

    [Fact]
    public void A_file_in_a_personal_folder_is_not_bundled()
    {
        this.Add("organisation.eap-config");

        var sameFolderWrittenDifferently = this.directory + Path.DirectorySeparatorChar;

        Assert.Null(EapConfigTask.FindBundledEapConfigFile(this.directory, ["", sameFolderWrittenDifferently]));
    }

    [Fact]
    public void A_folder_below_a_personal_folder_is_not_personal()
    {
        var file = this.Add("organisation.eap-config");

        Assert.Equal(file, EapConfigTask.FindBundledEapConfigFile(this.directory, [Path.GetDirectoryName(this.directory)!]));
    }

    [Fact]
    public void A_folder_that_does_not_exist_has_no_bundled_file()
    {
        Assert.Null(EapConfigTask.FindBundledEapConfigFile(Path.Combine(this.directory, "missing"), []));
    }
}
