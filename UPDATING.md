# Updating XRay 🔄

This guide covers how to update XRay when you have it installed as a global .NET tool.

---

## Quick Update

If you installed XRay from a local build, run these commands from the XRay repository:

```bash
# Navigate to your XRay repo
cd C:\Repos\GitHub\_ConsoleApps\XRay

# Pull latest changes (if using git)
git pull

# Rebuild and repackage
dotnet build
dotnet pack src/XRay.Cli -c Release -o ./nupkg

# Update the global tool
dotnet tool update --global --add-source ./nupkg XRay.Cli

# Verify the new version
xray --version
```

---

## Step-by-Step Instructions

### 1. Uninstall Current Version (Optional)

If you encounter issues updating, you can uninstall first:

```bash
dotnet tool uninstall --global XRay.Cli
```

### 2. Build the New Version

```bash
cd C:\Repos\GitHub\_ConsoleApps\XRay
dotnet build
dotnet pack src/XRay.Cli -c Release -o ./nupkg
```

### 3. Install/Update

**Update existing installation:**
```bash
dotnet tool update --global --add-source ./nupkg XRay.Cli
```

**Or fresh install:**
```bash
dotnet tool install --global --add-source ./nupkg XRay.Cli
```

### 4. Verify

```bash
xray --version
```

Expected output:
```
XRay v1.0.1
Universal File Reader CLI
https://github.com/chrissc6/XRay
```

---

## Troubleshooting

### "Tool already installed" error

Use `update` instead of `install`:
```bash
dotnet tool update --global --add-source ./nupkg XRay.Cli
```

### "Version not found" error

Make sure you rebuilt the package:
```bash
dotnet pack src/XRay.Cli -c Release -o ./nupkg --force
```

### Command not found after install

Add the .NET tools folder to your PATH:
- **Windows:** `%USERPROFILE%\.dotnet\tools`
- **Linux/Mac:** `~/.dotnet/tools`

### Check installed version vs package version

```bash
# See what's installed
dotnet tool list --global | findstr XRay

# See what's in the package
dir .\nupkg\*.nupkg
```

---

## Version History

| Version | Date | Notes |
|---------|------|-------|
| 1.0.1 | February 2026 | Documentation updates, schema fixes |
| 1.0.0 | January 2026 | Initial release |
