# Client Database Audit

Current dropdown clients rechecked 2026-10-25 for Build 76. Stable desktop releases only; beta/nightly releases are not promoted. Historical profiles remain available under Legacy. These are tracker announce profiles, not bundled torrent clients. The legacy-only BitComet, BitLord, BitSpirit, and burst! checks below are retained from 2026-09-16.

| Client family | Release check | Database action |
| --- | --- | --- |
| qBittorrent | [5.3.0 stable](https://github.com/qbittorrent/qBittorrent/releases/tag/release-5.3.0); [official news](https://www.qbittorrent.org/news) also records the intervening 5.2.4 release | Added 5.3.0 as the default, with `qBittorrent/5.3.0` and `-qB5300-`. Checked the default libtorrent 2.1.2 backend's query order, eight-digit uppercase key, suffix alphabet, and HTTP headers. Older profiles remain available. |
| uTorrent Classic | [Official download](https://www.utorrent.com/downloads/complete/track/stable/os/win/) and its [direct installer fallback](https://download-new.utorrent.com/endpoint/utorrent/os/windows/channel/direct?filename=utorrent_installer.exe): 3.6.0.47390 | Added 47390. Inspected signed installer and extracted core without executing them; verified PE version, composite version constant `113359134`, and announce format string. Updated User-Agent to `uTorrent/360(113359134)(47390)` and peer-ID build bytes to `%1e%b9`. |
| BitTorrent Classic | [Official download](https://www.bittorrent.com/downloads/complete/classic/) and its [direct installer fallback](https://download-new.utorrent.com/endpoint/bittorrent/os/windows/channel/direct?filename=bittorrent_installer.exe): 7.11.0.47391 | Added 47391. Inspected signed installer and extracted core without executing them; verified PE version, composite version constant `258062623`, and announce format string. Updated User-Agent to `BitTorrent/7110(258062623)(47391)` and peer-ID build bytes to `%1f%b9`. |
| Deluge | [2.2.0 stable tag](https://github.com/deluge-torrent/deluge/tags) and [publisher's PyPI release](https://pypi.org/project/deluge/); 2.2.1.dev0 is development | Retained 2.2.0. Its profile uses libtorrent's full URL-safe suffix alphabet, including digits, and explicitly models libtorrent 2.0.11.0, not every possible Deluge package. |
| rTorrent | [v0.16.26](https://github.com/rakshasa/rtorrent/releases/tag/v0.16.26), released 2026-10-22 | Added `rtorrent/0.16.26` and source-defined `-lt101A-` peer-ID prefix. Rechecked binary suffix, query order, padded lowercase key and headers. Default `trackers.numwant=-1` still omits that parameter. |
| ruTorrent | [5.3.19](https://github.com/Novik/ruTorrent/releases/tag/v5.3.19), released 2026-10-24 | Updated the paired label. ruTorrent is a Web UI; its version is not sent in the tracker announce identity. |
| Transmission | [4.1.4](https://github.com/transmission/transmission/releases/tag/4.1.4), released 2026-10-24 | Added `Transmission/4.1.4` and `-TR4140-`. Rechecked query order, checksummed base36 suffix, eight-digit uppercase key, default numwant 80 and stopped numwant 0. |
| Halite | [0.4.0.4](https://github.com/Eoinocal/Halite/releases/tag/Release-0.4.0.4); release title omits the leading zero | Added the final published release with libtorrent 1.0.7 request layout, `Halite v 0.4.0.4`, `-HL0404-` and variable-width hexadecimal keys. |
| BitTyrant | [1.1.1](https://bittyrant.cs.washington.edu/), released 2007-09-07 | Added final published release. Official JAR retains `AZ2500BT` and `AzureusBitTyrant 2.5.0.0BitTyrant`; removed the old template's duplicate port parameter. |
| Vuze / Azureus | [Official archive](https://sourceforge.net/projects/azureus/files/vuze/) still exposes 5.7.6.0; live site returned 403 | No newer release verified. Existing 5.7.7.0 profile retained unchanged for compatibility, but its release/protocol provenance remains unverified. It must not be treated as a verified current release. |
| BitComet | [2.21](https://www.bitcomet.com/en/downloads), released 2026-06-23; official ZIP inspected | New version confirmed, but complete current announce/peer/key format remains unverified. Existing 1.13/1.07 profiles remain Legacy. A local capture from 2.21 is needed before adding an accurate profile. |
| BitLord | [Official download page](https://www.bitlord.com/download) returned no usable release data; direct fetch failed DNS resolution | Current version and protocol unverified. Existing 1.1 profile remains Legacy; its BitComet-derived request must not be relabeled as a modern libtorrent client. |
| BitSpirit | [Official site](http://www.bitspirit.cc/en/) unavailable | Current version and protocol unverified from primary sources. Existing 3.5.0.275 profile remains Legacy. |
| burst! | [Official archive](https://sourceforge.net/projects/burst/files/) still lists 3.1.0b | No update found; retained. |

## Request Verification

- qBittorrent: [5.3.0 version definitions](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.0/src/base/version.h.in) and [session settings](https://github.com/qbittorrent/qBittorrent/blob/release-5.3.0/src/base/bittorrent/sessionimpl.cpp). Inspected libtorrent commit `aa09332d4a`, the 2.1.2 build identified by the official release news: [tracker query](https://github.com/arvidn/libtorrent/blob/aa09332d4a/src/http_tracker_connection.cpp), [HTTP headers](https://github.com/arvidn/libtorrent/blob/aa09332d4a/src/http_connection.cpp), [fingerprint encoding](https://github.com/arvidn/libtorrent/blob/aa09332d4a/src/fingerprint.cpp), [suffix alphabet](https://github.com/arvidn/libtorrent/blob/aa09332d4a/src/string_util.cpp), and [default settings](https://github.com/arvidn/libtorrent/blob/aa09332d4a/src/settings_pack.cpp). The profile models default encryption, zero corrupt/redundant bytes, a v1 info hash and no discovered external addresses.
- uTorrent / BitTorrent: downloaded the vendor's direct installers on the audit date, verified valid Authenticode signatures, and extracted the core EXEs with 7-Zip without installing or launching either client. Both cores contain the existing announce parameter format and their updated composite version constants. The User-Agent version encoding, peer-ID stable marker/build encoding, and HTTP header layout follow the existing stable profiles; these were not confirmed by a runtime packet capture.
- Deluge: [2.2.0 core](https://github.com/deluge-torrent/deluge/blob/deluge-2.2.0/deluge/core/core.py) generates `-DE220s-` and includes the linked libtorrent version in User-Agent.
- rTorrent: [version and User-Agent](https://github.com/rakshasa/rtorrent/blob/v0.16.26/configure.ac), [libtorrent identity](https://github.com/rakshasa/libtorrent/blob/v0.16.26/configure.ac), [announce URL](https://github.com/rakshasa/libtorrent/blob/v0.16.26/src/tracker/tracker_http.cc), [binary peer suffix](https://github.com/rakshasa/libtorrent/blob/v0.16.26/src/torrent/torrent.cc), [default numwant](https://github.com/rakshasa/rtorrent/blob/v0.16.26/src/command_tracker.cc), [libcurl options](https://github.com/rakshasa/libtorrent/blob/v0.16.26/src/net/curl_get.cc).
- Transmission: [version/prefix](https://github.com/transmission/transmission/blob/4.1.4/CMakeLists.txt), [peer checksum and User-Agent](https://github.com/transmission/transmission/blob/4.1.4/libtransmission/session.cc), [announce URL](https://github.com/transmission/transmission/blob/4.1.4/libtransmission/announcer-http.cc), [numwant and stop behavior](https://github.com/transmission/transmission/blob/4.1.4/libtransmission/announcer.cc), [libcurl headers](https://github.com/transmission/transmission/blob/4.1.4/libtransmission/web.cc).
- Halite: [version constants](https://github.com/Eoinocal/Halite/blob/Release-0.4.0.4/src/halTorrentDefines.hpp), [session settings](https://github.com/Eoinocal/Halite/blob/Release-0.4.0.4/src/halSession.cpp), [libtorrent 1.0.7 announce URL](https://github.com/arvidn/libtorrent/blob/libtorrent-1_0_7/src/http_tracker_connection.cpp).
- BitTyrant: [official changelog](https://bittyrant.cs.washington.edu/changelog.txt) and [official release archive](https://bittyrant.cs.washington.edu/dist_090607/BitTyrant-Linux32.tar.bz2), inspected with `javap` without launching the client.

Source inspection verifies the modeled defaults, not every possible installation. libcurl compression headers depend on build options; rTorrent and Transmission profiles advertise the gzip/deflate codecs RM supports. Optional externally discovered IPv4/IPv6 addresses and tracker-returned IDs are not modeled by these static templates. No claim of byte-for-byte equivalence to all upstream builds is made, and no live tracker traffic was used for verification.

Profiles describe outgoing tracker requests. HTTP response headers belong to the tracker server and are not a torrent client version identity.

## Configuration And Packaging

The 59 shipped `.client` files are embedded automatically by `Source/RM.csproj`. They load directly from the application without extracting files or requiring a `clients` directory. An optional `clients` folder beside the EXE can add profiles or override embedded profiles by case-insensitive filename; removing an override restores the embedded version. When upgrading an existing installation, old external profiles with matching filenames still take precedence.

The shipped default now explicitly selects qBittorrent 5.3.0. New global and per-torrent settings save a stable profile filename, so adding or reordering clients does not change the selection. Index-only settings migrate against the previous Build 74 list; missing profiles fall back to qBittorrent or the first available client. Older/custom index-only lists cannot be reconstructed reliably without their original profile directory.

Offline tests check the existing HTTP header normalization for every profile, loading without an external directory, custom profiles, overrides, and malformed external XML. Binary peer-ID generation now includes byte 255 and preserves binary bytes when uppercase percent encoding is requested.

Build 76 contains the updated embedded database. Previous build folders are not modified. A fresh build or publish is required to update embedded profiles; copying new profiles into an old EXE is insufficient for versions requiring newer generators.

Run the offline checks:

```powershell
dotnet run --project Tests/ClientProfiles/ClientProfiles.csproj -c Release
```

## Inspected Downloads

SHA-256 of the official packages inspected on 2026-10-25:

```text
uTorrent 3.6.0.47390 installer
B1646A1A4880C319856801B2799B0B2BFED256C7E18DE3DAED182261E696F44E
uTorrent 3.6.0.47390 extracted core
FF5415B72CEF625FCA65F002BB1A27CABE652264A722342028C5C523EA0874A2
BitTorrent 7.11.0.47391 installer
7B8F4935B293DE6DB80AD270B019E2B8AD035C5B3B88F6C415494E1E28041164
BitTorrent 7.11.0.47391 extracted core
B1C2A1724281A1DDCBC9F1506CE9F992C739BCB434EE8FAEB0A905CE2B16E501
```

Historical package checks from 2026-09-16:

```text
uTorrent 3.6.0.47254 installer
E2837E13D80E4602B0C2D711C6D6C17217F4A80C8FF0B33DD90DF219F025F3B7
BitTorrent 7.11.0.47255 installer
E26E4495D2B67B68B5E40FA923345D37E20F346B3DD19996AF2FA166F9883C5A
BitComet 2.21 ZIP
D305A824FEE8DB010BB9F4FDFB272DE830124889261C1044346C2FFF17F01090
```
