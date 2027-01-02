using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Documents;
using WinArcherPet.Characters;

namespace WinArcherPet.Windows;

public partial class AboutWindow : Window
{
    public const string DefaultRepositoryUrl = "https://github.com/LucasMetal/WinArcherPet";

    public AboutWindow(string? characterId = null)
    {
        InitializeComponent();
        PopulateMetadata();
        PopulatePreview(characterId);
    }

    private void PopulateMetadata()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var name = assembly.GetName();

        string product = assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product
            ?? name.Name
            ?? "Windows Archer Pet";
        string description = assembly.GetCustomAttribute<AssemblyDescriptionAttribute>()?.Description
            ?? "A lightweight cartoon archer desktop pet for Windows that roams, aims, and shoots arrows across your screen.";
        string author = assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company
            ?? "Lucas G. Devescovi";
        string copyright = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright
            ?? "Copyright \u00A9 2026 Lucas G. Devescovi";

        string rawInfoVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? name.Version?.ToString(3)
            ?? "1.0.0";
        int plusIndex = rawInfoVersion.IndexOf('+');
        string displayVersion = plusIndex >= 0 ? rawInfoVersion[..plusIndex] : rawInfoVersion;
        string assemblyVersion = name.Version?.ToString() ?? displayVersion;

        string repoUrl = assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, "RepositoryUrl", StringComparison.OrdinalIgnoreCase))
            ?.Value
            ?? DefaultRepositoryUrl;

        string licenseUrl = $"{repoUrl.TrimEnd('/')}/blob/main/LICENSE";

        Title = $"About {product}";
        ProductTitleText.Text = product;
        VersionBadgeText.Text = $"v{displayVersion}";
        DescriptionText.Text = description;

        VersionDetailText.Text = displayVersion == assemblyVersion
            ? displayVersion
            : $"{displayVersion} ({assemblyVersion})";
        AuthorText.Text = author;
        CopyrightText.Text = copyright;

        LicenseLink.NavigateUri = new Uri(licenseUrl);
        RepoLink.NavigateUri = new Uri(repoUrl);
        RepoLink.Inlines.Clear();
        RepoLink.Inlines.Add(new Run(repoUrl));

        RuntimeText.Text = $"{RuntimeInformation.FrameworkDescription} ({RuntimeInformation.ProcessArchitecture})";
        OsText.Text = $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})";
    }

    private void PopulatePreview(string? characterId)
    {
        try
        {
            var previewCharacter = CharacterRegistry.Create(characterId ?? "indian_archer");
            previewCharacter.Update(new CharacterRenderState(
                WorldAimAngleRad: -0.15,
                FacingLeft: false,
                DrawProgress: 0.0,
                RecoilProgress: 0.0,
                Activity: CharacterActivity.Idle,
                ActivityTime: 0.25,
                TotalTime: 0.25,
                IsBlinking: false));
            CharacterPreviewHost.Child = previewCharacter.RootVisual;
        }
        catch
        {
            // Keep dialog functional even if a character preview fails to initialize.
        }
    }

    private void OnLinkClick(object sender, RoutedEventArgs e)
    {
        if (sender is Hyperlink { NavigateUri: Uri uri })
        {
            TryShellOpen(uri.AbsoluteUri);
        }
    }

    private static void TryShellOpen(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target)
            {
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore if no default handler is available.
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
