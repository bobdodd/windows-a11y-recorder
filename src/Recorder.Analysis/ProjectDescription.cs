using System.Security.Cryptography;
using System.Text;

namespace Recorder.Analysis;

/// <summary>
/// A project's description (projects.md, "The project's description";
/// owner, 2026-12-16): what the app is for and who uses it, the example
/// content to type, and the instructions for the recorder, each the text
/// the tester typed, trimmed, or null where none was typed. The test
/// account's password is held only as protected for the Windows user, or
/// null for none; it is never shown again, never given to a model and
/// never written to a marker or report.
/// </summary>
public sealed record ProjectDescription(string? Purpose, string? ExampleContent, string? Instructions)
{
    public static ProjectDescription None { get; } = new(null, null, null);

    /// <summary>The test account's password, protected for the Windows user, or null for none.</summary>
    public string? ProtectedTestPassword { get; init; }

    /// <summary>A part of the description as typed: trimmed, or null where only white space or nothing was typed.</summary>
    public static string? Part(string? typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();

    /// <summary>The description from the parts as typed, each trimmed, with the protected password kept as given.</summary>
    public static ProjectDescription Typed(string? purpose, string? exampleContent, string? instructions, string? protectedTestPassword) =>
        new(Part(purpose), Part(exampleContent), Part(instructions)) { ProtectedTestPassword = protectedTestPassword };
}

/// <summary>
/// Protects a project's test account password for the current Windows
/// user with the Windows Data Protection API, with its own entropy so that
/// it cannot be read as the project's API key.
/// </summary>
public sealed class CurrentUserTestPasswordProtector
{
    private static readonly byte[] Entropy = "windows-a11y-recorder/test-account-password"u8.ToArray();

    public string Protect(string password) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), Entropy, DataProtectionScope.CurrentUser));

    public string Unprotect(string protectedPassword) =>
        Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedPassword), Entropy, DataProtectionScope.CurrentUser));
}
