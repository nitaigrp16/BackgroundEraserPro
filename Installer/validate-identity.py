#!/usr/bin/env python3
"""Validates official Microsoft Store identity across AppxManifest.xml, AppIdentity.cs, and BackgroundEraserPro.iss."""
import hashlib
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
EXPECTED = {
    "AppName": "Background Eraser Pro",
    "Name": "NitaiStudio.BackgroundEraserPro",
    "Publisher": "CN=BEDDC7D9-ACD5-4D93-AEC9-C98C64F43592",
    "PublisherDisplayName": "Nitai Studio",
    "PFN": "NitaiStudio.BackgroundEraserPro_pd867tecq7eyy",
    "SID": "S-1-15-2-4261075937-2491962776-2326571305-428341359-1840685011-3633689302-4287667648",
    "Website": "https://www.nitaistudio.org",
    "Email": "support@nitaistudio.org",
}


def compute_publisher_id(publisher: str) -> str:
    """Computes the Microsoft Store 13-char Crockford Base32 PublisherId from Identity/@Publisher."""
    alpha = "0123456789abcdefghjkmnpqrstvwxyz"
    val = int.from_bytes(hashlib.sha256(publisher.encode("utf-16le")).digest()[:8], "big") << 1
    out = ""
    for _ in range(13):
        out = alpha[val & 31] + out
        val >>= 5
    return out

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

# 1b. Cryptographically verify PFN computed from Identity/@Name + Identity/@Publisher
if identity is not None:
    computed_pfn = f"{identity.attrib.get('Name', '')}_{compute_publisher_id(identity.attrib.get('Publisher', ''))}"
    if computed_pfn != EXPECTED["PFN"]:
        errors.append(f"Computed PFN mismatch: got {computed_pfn}, expected {EXPECTED['PFN']}")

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

# 4. Validate build-msix.ps1 and AboutView.xaml
msix_ps1 = (ROOT / "Installer" / "Package" / "build-msix.ps1").read_text(encoding="utf-8")
for k in ("Name", "Publisher", "PublisherDisplayName"):
    if EXPECTED[k] not in msix_ps1:
        errors.append(f"build-msix.ps1 missing exact {k}: {EXPECTED[k]}")

about_xaml = (ROOT / "src" / "BackgroundEraserPro" / "Views" / "AboutView.xaml").read_text(encoding="utf-8")
for k in ("Name", "Publisher", "PublisherDisplayName", "PFN", "SID"):
    if EXPECTED[k] not in about_xaml:
        errors.append(f"AboutView.xaml missing exact {k}: {EXPECTED[k]}")

if errors:
    print("VALIDATION FAILED:")
    for e in errors:
        print("  -", e)
    sys.exit(1)

print("ALL IDENTITY & MSIX MANIFEST CHECKS PASSED!")
for k, v in EXPECTED.items():
    print(f"  {k}: {v}")
