#!/usr/bin/env python3
"""Validates official Microsoft Store identity across AppxManifest.xml, AppIdentity.cs, and BackgroundEraserPro.iss."""
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
EXPECTED = {
    "AppName": "Background Eraser Pro",
    "Name": "NitaiStudio.BackgroundEraserPro",
    "Publisher": "CN=BEDDC7D9-AC5D-4D93-AEC9-C98C64F43592",
    "PublisherDisplayName": "Nitai Studio",
    "PFN": "NitaiStudio.BackgroundEraserPro_pd867tecq7eyy",
    "SID": "S-1-15-2-4261075937-2491962776-2326571305-428341359-1840685011-3633689302-4287667648",
    "Website": "https://www.nitaistudio.org",
    "Email": "support@nitaistudio.org",
}

errors = []

# 1. Validate AppxManifest.xml
manifest_path = ROOT / "Installer" / "Package" / "AppxManifest.xml"
tree = ET.parse(manifest_path)
root_el = tree.getroot()
ns = {
    "m": "http://schemas.microsoft.com/appx/manifest/foundation/windows10",
    "uap": "http://schemas.microsoft.com/appx/manifest/uap/windows10",
}
identity = root_el.find("m:Identity", ns)
props = root_el.find("m:Properties", ns)
if identity is None or identity.attrib.get("Name") != EXPECTED["Name"]:
    errors.append("AppxManifest Identity/@Name mismatch")
if identity is None or identity.attrib.get("Publisher") != EXPECTED["Publisher"]:
    errors.append("AppxManifest Identity/@Publisher mismatch")
if identity is None or identity.attrib.get("ProcessorArchitecture") != "x64":
    errors.append("AppxManifest ProcessorArchitecture must be x64")
if props is None or props.findtext("m:DisplayName", namespaces=ns) != EXPECTED["AppName"]:
    errors.append("AppxManifest DisplayName mismatch")
if props is None or props.findtext("m:PublisherDisplayName", namespaces=ns) != EXPECTED["PublisherDisplayName"]:
    errors.append("AppxManifest PublisherDisplayName mismatch")

# Verify referenced assets exist
assets_dir = ROOT / "Installer" / "Package"
for attr_val in [
    "Assets/StoreLogo.png",
    "Assets/Square150x150Logo.png",
    "Assets/Square44x44Logo.png",
    "Assets/Wide310x150Logo.png",
    "Assets/Square310x310Logo.png",
    "Assets/Square71x71Logo.png",
    "Assets/SplashScreen.png",
]:
    if not (assets_dir / attr_val).exists():
        errors.append(f"Missing MSIX visual asset: {attr_val}")

# 2. Validate AppIdentity.cs
id_cs = (ROOT / "src" / "BackgroundEraserPro.Core" / "Models" / "AppIdentity.cs").read_text(encoding="utf-8")
for k, v in EXPECTED.items():
    if v not in id_cs:
        errors.append(f"AppIdentity.cs missing exact {k}: {v}")

# 3. Validate BackgroundEraserPro.iss
iss = (ROOT / "Installer" / "BackgroundEraserPro.iss").read_text(encoding="utf-8")
for k in ("AppName", "PublisherDisplayName", "Name", "PFN", "Website", "Email"):
    if EXPECTED[k] not in iss:
        errors.append(f"BackgroundEraserPro.iss missing {k}: {EXPECTED[k]}")

if errors:
    print("VALIDATION FAILED:")
    for e in errors:
        print("  -", e)
    sys.exit(1)

print("ALL IDENTITY & MSIX MANIFEST CHECKS PASSED!")
for k, v in EXPECTED.items():
    print(f"  {k}: {v}")
