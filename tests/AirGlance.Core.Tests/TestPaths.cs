namespace AirGlance.Core.Tests;

/// <summary>
/// Paths that tests read straight from the repository, such as the bundled ICC profile and
/// the table generated from it. They are not copied next to the test binaries because they
/// are product resources, not test assets.
/// </summary>
internal static class TestPaths
{
    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AirGlance.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("The repository root could not be found.");
    }

    public static string Resource(string name) =>
        Path.Combine(RepositoryRoot(), "src", "AirGlance.Core", "Resources", name);
}
