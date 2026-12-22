using System.Text;

namespace Novolis.Apps.Manifest;

/// <summary>
/// Builds a per-user Linux installer, the counterpart of the Windows Inno setup.
/// The download is a shell script with the published payload appended. Running it
/// installs under the user data directory, adds an applications-menu entry, and
/// leaves user documents in place on uninstall.
/// </summary>
internal static class LinuxUserInstaller
{
    internal const string PayloadMarker = "__NOVOLIS_PAYLOAD__";

    internal static string Build(
        string publishDir,
        string installerPath,
        string appKey,
        string displayName,
        string exeName,
        string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publishDir);
        ArgumentException.ThrowIfNullOrWhiteSpace(installerPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(appKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(exeName);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);

        if (!Directory.Exists(publishDir))
            throw new DirectoryNotFoundException(publishDir);

        var payloadPath = installerPath + ".payload.tar.gz";
        if (File.Exists(payloadPath))
            File.Delete(payloadPath);

        ProcessRunner.Run("tar", publishDir, ["-czf", payloadPath, "."]);

        var script = BuildScript(appKey, displayName, exeName, version);
        var directory = Path.GetDirectoryName(Path.GetFullPath(installerPath));
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        using (var output = File.Create(installerPath))
        {
            var header = Encoding.UTF8.GetBytes(script);
            output.Write(header, 0, header.Length);
            using var payload = File.OpenRead(payloadPath);
            payload.CopyTo(output);
        }

        File.Delete(payloadPath);
        return installerPath;
    }

    internal static string BuildScript(string appKey, string displayName, string exeName, string version)
    {
        var key = ShellQuote(appKey);
        var name = ShellQuote(displayName);
        var exe = ShellQuote(exeName);
        var ver = ShellQuote(version);

        var script = string.Join('\n',
        [
            "#!/bin/sh",
            $"# Novolis per-user installer for {displayName} {version}",
            "set -eu",
            "",
            $"APP_KEY={key}",
            $"APP_NAME={name}",
            $"EXE_NAME={exe}",
            $"APP_VERSION={ver}",
            "",
            "if [ \"$(id -u)\" -eq 0 ]; then",
            "  echo \"Install $APP_NAME as your user. Do not run this installer with sudo.\"",
            "  exit 1",
            "fi",
            "",
            "DATA_HOME=\"${XDG_DATA_HOME:-$HOME/.local/share}\"",
            "INSTALL_ROOT=\"$DATA_HOME/novolis/programs/$APP_KEY\"",
            "DESKTOP_DIR=\"$DATA_HOME/applications\"",
            "ICON_DIR=\"$DATA_HOME/icons/hicolor/256x256/apps\"",
            "DESKTOP_FILE=\"$DESKTOP_DIR/novolis-$APP_KEY.desktop\"",
            "ICON_FILE=\"$ICON_DIR/novolis-$APP_KEY.png\"",
            "",
            $"PAYLOAD_LINE=$(awk '/^{PayloadMarker}$/{{print NR + 1; exit}}' \"$0\")",
            "if [ -z \"$PAYLOAD_LINE\" ]; then",
            "  echo \"Installer payload is missing.\"",
            "  exit 1",
            "fi",
            "",
            "TMP=$(mktemp -d)",
            "trap 'rm -rf \"$TMP\"' EXIT",
            "tail -n +\"$PAYLOAD_LINE\" \"$0\" | tar -xz -C \"$TMP\"",
            "",
            "if [ ! -f \"$TMP/$EXE_NAME\" ]; then",
            "  echo \"Published program $EXE_NAME was not found in the installer.\"",
            "  exit 1",
            "fi",
            "",
            "rm -rf \"$INSTALL_ROOT\"",
            "mkdir -p \"$INSTALL_ROOT\" \"$DESKTOP_DIR\" \"$ICON_DIR\"",
            "cp -a \"$TMP\"/. \"$INSTALL_ROOT\"/",
            "chmod +x \"$INSTALL_ROOT/$EXE_NAME\"",
            "",
            "if [ -f \"$INSTALL_ROOT/icon.png\" ]; then",
            "  cp \"$INSTALL_ROOT/icon.png\" \"$ICON_FILE\"",
            "  ICON_VALUE=\"novolis-$APP_KEY\"",
            "else",
            "  ICON_VALUE=\"$INSTALL_ROOT/$EXE_NAME\"",
            "fi",
            "",
            "cat > \"$DESKTOP_FILE\" <<EOF",
            "[Desktop Entry]",
            "Type=Application",
            "Name=$APP_NAME",
            "Comment=$APP_NAME $APP_VERSION",
            "Exec=$INSTALL_ROOT/$EXE_NAME",
            "Icon=$ICON_VALUE",
            "Terminal=false",
            "Categories=Utility;",
            "StartupNotify=true",
            "EOF",
            "chmod +x \"$DESKTOP_FILE\"",
            "",
            "cat > \"$INSTALL_ROOT/uninstall.sh\" <<EOF",
            "#!/bin/sh",
            "set -eu",
            "rm -rf \"$INSTALL_ROOT\"",
            "rm -f \"$DESKTOP_FILE\" \"$ICON_FILE\"",
            "if command -v update-desktop-database >/dev/null 2>&1; then",
            "  update-desktop-database \"$DESKTOP_DIR\" >/dev/null 2>&1 || true",
            "fi",
            "echo \"Removed $APP_NAME. Documents and settings were left in place.\"",
            "EOF",
            "chmod +x \"$INSTALL_ROOT/uninstall.sh\"",
            "",
            "if command -v update-desktop-database >/dev/null 2>&1; then",
            "  update-desktop-database \"$DESKTOP_DIR\" >/dev/null 2>&1 || true",
            "fi",
            "",
            "echo \"Installed $APP_NAME $APP_VERSION\"",
            "echo \"Open it from the applications menu, or run:\"",
            "echo \"  $INSTALL_ROOT/$EXE_NAME\"",
            "echo \"Uninstall with:\"",
            "echo \"  $INSTALL_ROOT/uninstall.sh\"",
            "exit 0",
            PayloadMarker,
            "",
        ]);
        return script;
    }

    internal static string ShellQuote(string value) =>
        "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
}
