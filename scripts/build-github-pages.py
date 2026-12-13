#!/usr/bin/env python3
"""Assemble the static GitHub Pages mirror of the licence portal.

The live portal is an ASP.NET app (account, licence download, PayOS). GitHub Pages can only serve
files, so this script publishes the public information pages plus the newest CI build as a static
download page. Prices come from `src/Pos.Portal.Web/appsettings.json`; plan modules mirror
`PortalPlanCatalog.All` (keep them in step when the catalogue changes).

Usage:
    python scripts/build-github-pages.py --tag v1.0.0-557 --output artifacts/pages \
        --download-source artifacts/portal-releases [--base-url https://owner.github.io/Pos]
"""
import argparse
import hashlib
import html
import json
import re
import shutil
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parent.parent
WEB = ROOT / "src" / "Pos.Portal.Web"
OUTPUT_LINKS = "./"

NAV = [
    ("demo/", "Dùng thử web"),
    ("pricing.html", "Bảng giá"),
    ("install.html", "Cài đặt"),
    ("contact.html", "Hỗ trợ"),
    ("download.html", "Tải về"),
]

# Subscription entitlements (SubscriptionPlanModules), not the perpetual plan lines.
PLANS = [
    ("mini", "ORKOI Mini", "sales backup reports"),
    ("lite", "ORKOI Lite", "sales backup reports tables customer-profiles promotions"),
    ("standard", "ORKOI Standard", "sales backup reports tables customer-profiles promotions reservations self-order waiter-lan workforce advanced-pricing"),
    ("pro-fnb", "ORKOI Pro F&B", "sales backup reports tables customer-profiles promotions reservations self-order waiter-lan workforce advanced-pricing inventory loyalty multi-branch-reports"),
]

MODULE_LABELS = {
    "sales": "Quản lý món và thực đơn",
    "backup": "Backup dữ liệu",
    "tables": "Bàn ăn và khu vực",
    "reservations": "Đặt bàn",
    "customer-profiles": "Hồ sơ khách hàng",
    "self-order": "QR tự gọi món",
    "waiter-lan": "Thiết bị phục vụ LAN",
    "workforce": "Nhân sự",
    "advanced-pricing": "Giá và phụ phí nâng cao",
    "kitchen": "Bếp/bar và phiếu chế biến",
    "inventory": "Kho, công thức và nhà cung cấp",
    "loyalty": "Khách hàng, tích điểm và hạng",
    "promotions": "Khuyến mãi",
    "reports": "Báo cáo cơ bản",
    "multi-branch-reports": "Báo cáo chi nhánh bằng file",
}

ROLE_LABELS = {
    "local": ("Máy đơn", "Một máy tính tiền duy nhất tại quán, không nối máy phụ."),
    "lan-server": ("Máy chủ quán", "Máy chủ dữ liệu cho các máy phụ trong mạng LAN nội bộ."),
    "lan-client": ("Máy phụ", "Máy tính bảng hoặc điện thoại bán hàng, nối vào máy chủ quán."),
}


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1 << 20), b""):
            digest.update(chunk)
    return digest.hexdigest()


def vnd(value: int) -> str:
    return f"{value:,}".replace(",", ".") + " đ"


def layout(title: str, body: str, description: str = "ORKOI — phần mềm thu ngân cho quán, chạy trên Windows và Android.") -> str:
    nav = "".join(f'<a href="{href}">{label}</a>' for href, label in NAV)
    return f"""<!DOCTYPE html>
<html lang="vi" class="portal-document">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>{html.escape(title)}</title>
    <meta name="description" content="{html.escape(description)}" />
    <meta name="theme-color" content="#f3efe4" />
    <link rel="icon" href="favicon.svg" type="image/svg+xml" />
    <link rel="stylesheet" href="fonts.css" />
    <link rel="stylesheet" href="portal.css" />
</head>
<body class="portal-body">
    <a class="portal-skip" href="#main-content">Bỏ qua điều hướng, tới nội dung</a>
    <header class="portal-header">
        <div class="portal-header-inner">
            <a class="portal-brand" href="./" aria-label="ORKOI — trang chủ">
                <span class="portal-brand-mark" aria-hidden="true">O.</span>
                <span class="portal-brand-name">ORKOI</span>
                <span class="portal-brand-tag">Thu ngân<br />Windows &amp; Android</span>
            </a>
            <nav class="portal-nav" aria-label="Điều hướng chính">{nav}</nav>
        </div>
    </header>
    <div class="portal-shell">
        <main id="main-content">
{body}
        </main>
        <footer class="portal-footer">
            <div class="portal-footer-inner">
                <div class="portal-footer-intro">
                    <div class="portal-footer-brand"><span aria-hidden="true">O.</span>ORKOI</div>
                    <p>Phần mềm thu ngân cho quán ăn, cà phê và cửa hàng nhỏ. Chạy trên Windows và Android, dữ liệu bán hàng nằm tại máy quán.</p>
                </div>
                <div>
                    <h2>Sản phẩm</h2>
                    <ul>
                        <li><a href="download.html">Tải về</a></li>
                        <li><a href="pricing.html">Bảng giá</a></li>
                        <li><a href="install.html">Hướng dẫn cài đặt</a></li>
                    </ul>
                </div>
                <div>
                    <h2>Tài khoản</h2>
                    <ul>
                        <li><a href="pricing.html">Gói thuê bao</a></li>
                        <li><a href="install.html">Thiết lập ban đầu</a></li>
                    </ul>
                </div>
                <div>
                    <h2>Hỗ trợ</h2>
                    <ul>
                        <li><a href="contact.html">Liên hệ</a></li>
                        <li><a href="download.html">Tải lại bộ cài</a></li>
                    </ul>
                </div>
                <div class="portal-footer-base">
                    <span>ORKOI POS · Bản công khai trên GitHub Pages · Dữ liệu bán hàng lưu tại máy quán</span>
                    <span>Giá niêm yết bằng VND · Windows &amp; Android</span>
                </div>
            </div>
        </footer>
    </div>
</body>
</html>
"""


def load_prices() -> dict:
    config = json.loads((WEB / "appsettings.json").read_text(encoding="utf-8"))
    return config["Portal"]["SubscriptionPrices"]


def plan_cards(prices: dict, period: str) -> str:
    cards = []
    for code, name, modules in PLANS:
        amount = prices[code]["Yearly" if period == "yearly" else "Monthly"]
        rows = "".join(f"<li>{html.escape(MODULE_LABELS[m])}</li>" for m in modules.split())
        cards.append(f"""<div class="ui-card portal-plan-card">
                <div class="ui-card-header"><h3 class="ui-card-title">{html.escape(name)}</h3>
                <div class="ui-card-description">Thanh toán theo {'năm' if period == 'yearly' else 'tháng'}</div></div>
                <div class="portal-price">{vnd(amount)}</div>
                <div class="ui-card-body"><ul class="portal-list">{rows}</ul></div>
                <div class="ui-card-footer"><a class="ui-btn ui-btn-outline ui-btn-sm" href="download.html">Chọn gói</a></div>
            </div>""")
    return "\n".join(cards)


def release_files(download_source: Path, tag: str) -> list:
    files = []
    for path in sorted(download_source.glob("*")):
        if path.suffix.lower() not in (".exe", ".zip", ".apk"):
            continue
        name = path.name.lower()
        platform = "android" if path.suffix.lower() == ".apk" else "windows"
        # Published names drop the LAN wording: `-server` / `-client` mark the LAN roles, otherwise Local.
        role = "lan-server" if "-server" in name else ("lan-client" if "-client" in name else "local")
        kind = "installer" if path.suffix.lower() in (".exe", ".apk") else "update"
        files.append({"path": path, "platform": platform, "role": role, "kind": kind})
    role_order = {"local": 0, "lan-server": 1, "lan-client": 2}
    files.sort(key=lambda f: (f["platform"] != "windows", role_order[f["role"]], f["kind"]))
    return files


def _render_release_sections(entries: list[dict], tag: str) -> str:
    blocks = []
    for group, heading in (("windows", "Windows 10 / 11 · 64-bit"), ("android", "Android · APK trực tiếp")):
        group_entries = [e for e in entries if e["platform"] == group]
        if not group_entries:
            continue
        cards = []
        for entry in group_entries:
            role_label, role_desc = ROLE_LABELS[entry["role"]]
            label = "Cài đặt Windows (.exe)" if entry["isInstaller"] and group == "windows" else (
                "Tải về & cài đặt (.apk)" if group == "android" else "Gói cập nhật (.zip)")
            cards.append(f"""<div class="ui-card portal-release-card">
                <div class="ui-card-header"><div class="portal-row"><span class="portal-platform-chip" aria-hidden="true">{'WIN' if group == 'windows' else 'APK'}</span>
                <h3 class="ui-card-title">{html.escape(role_label)}</h3><span class="ui-badge portal-mono">{html.escape(entry.get('releaseTag', tag))}</span></div>
                <div class="ui-card-description">{html.escape(role_desc)}</div></div>
                <div class="ui-card-body"><div class="portal-kv-box">
                <div class="portal-kv-row"><span class="portal-kv-label">Dung lượng</span><span class="portal-kv-value">{entry['sizeBytes'] / (1024 * 1024):.1f} MB</span></div>
                <div class="portal-kv-row"><span class="portal-kv-label">Tệp</span><span class="portal-kv-value portal-mono">{html.escape(entry['fileName'])}</span></div></div>
                <div class="portal-actions"><a class="ui-btn" href="{html.escape(entry['url'])}">{label}</a></div></div>
            </div>""")
        blocks.append(f"""<section class="portal-page-section" aria-labelledby="{group}-title">
        <p class="portal-section-kicker">{'Máy tính bàn &amp; laptop' if group == 'windows' else 'Điện thoại &amp; tablet'}</p>
        <h2 id="{group}-title">{heading}</h2>
        <div class="portal-grid portal-grid-2">{''.join(cards)}</div></section>""")
    return "\n".join(blocks)


def release_cards(files: list, tag: str, release_notes: str) -> tuple[str, list]:
    feed = []
    entries = []
    for entry in files:
        asset = f"https://github.com/magnumopus161/Pos/releases/download/{tag}/{entry['path'].name}"
        role_label, _ = ROLE_LABELS[entry["role"]]
        size_bytes = entry["path"].stat().st_size
        is_installer = entry["kind"] == "installer"
        entries.append({
            "platform": entry["platform"],
            "role": entry["role"],
            "fileName": entry["path"].name,
            "sizeBytes": size_bytes,
            "url": asset,
            "isInstaller": is_installer,
            "releaseTag": tag,
        })
        if not is_installer:
            continue
        feed.append({
            "platform": entry["platform"],
            "role": entry["role"],
            "roleLabel": role_label,
            "version": "1.0.0",
            "build": int(tag.rsplit("-", 1)[-1]) if tag.rsplit("-", 1)[-1].isdigit() else 0,
            "releaseNotes": release_notes,
            "publishedAtUtc": datetime.now(timezone.utc).isoformat(),
            "downloadUrl": asset,
            "downloadFileName": entry["path"].name,
            "downloadSizeBytes": size_bytes,
            "downloadSha256": sha256(entry["path"]),
            "updateUrl": asset,
            "updateFileName": entry["path"].name,
            "updateSizeBytes": size_bytes,
            "updateSha256": sha256(entry["path"]),
        })
    return _render_release_sections(entries, tag), feed


def release_cards_from_feed(existing_feed: list, tag: str) -> str:
    entries = [{
        "platform": item["platform"],
        "role": item["role"],
        "fileName": item["downloadFileName"],
        "sizeBytes": item["downloadSizeBytes"],
        "url": item["downloadUrl"],
        "isInstaller": item["downloadFileName"].lower().endswith((".exe", ".apk")),
        "releaseTag": _release_tag_from_url(item["downloadUrl"]) or tag,
    } for item in existing_feed]
    return _render_release_sections(entries, tag)


def preserve_windows_update_cards(existing_html: str, cards: str) -> str:
    windows_start = existing_html.find('aria-labelledby="windows-title"')
    android_start = existing_html.find('aria-labelledby="android-title"')
    if windows_start < 0 or android_start < 0 or android_start <= windows_start:
        return cards

    existing_windows = existing_html[windows_start:android_start]
    card_pattern = re.compile(
        r'<div class="ui-card portal-release-card">'
        r'(?:(?!<div class="ui-card portal-release-card">).)*?\.zip'
        r'(?:(?!<div class="ui-card portal-release-card">).)*?</a></div></div>\s*</div>',
        re.DOTALL,
    )
    update_cards = [match.group(0) for match in card_pattern.finditer(existing_windows)]
    if not update_cards:
        return cards

    windows_start = cards.find('aria-labelledby="windows-title"')
    android_start = cards.find('aria-labelledby="android-title"')
    if windows_start < 0 or android_start < 0 or android_start <= windows_start:
        return cards

    windows = cards[windows_start:android_start]
    for update_card in update_cards:
        href_match = re.search(r'<a class="ui-btn" href="([^"]+\.zip)">', update_card)
        if href_match and href_match.group(1) in windows:
            continue
        closing = "</div></div></section>"
        position = windows.rfind(closing)
        if position >= 0:
            windows = windows[:position] + "</div>" + update_card + windows[position + len("</div>"):]

    return cards[:windows_start] + windows + cards[android_start:]


def _release_tag_from_url(url: str) -> str | None:
    path = urlsplit(url).path
    marker = "/releases/download/"
    if marker not in path:
        return None
    return path.split(marker, 1)[1].split("/", 1)[0]


def write(name: str, content: str) -> None:
    (OUTPUT / name).write_text(content, encoding="utf-8")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--tag", required=True)
    parser.add_argument("--output", default="artifacts/pages")
    parser.add_argument("--download-source", default="artifacts/portal-releases")
    parser.add_argument("--demo-source", default="")
    parser.add_argument("--release-notes", default="B\u1ea3n d\u1ef1ng GitHub Actions thay th\u1ebf.")
    args = parser.parse_args()

    global OUTPUT
    OUTPUT = (ROOT / args.output).resolve()
    existing_feed_payload = None
    existing_feed_path = OUTPUT / "releases" / "latest.json"
    existing_download_html = ""
    existing_download_path = OUTPUT / "download.html"
    if existing_download_path.exists():
        try:
            existing_download_html = existing_download_path.read_text(encoding="utf-8")
        except OSError:
            existing_download_html = ""
    if existing_feed_path.exists():
        try:
            existing_feed_payload = json.loads(existing_feed_path.read_text(encoding="utf-8"))
        except (OSError, json.JSONDecodeError):
            existing_feed_payload = None

    if OUTPUT.exists():
        # Keep the throw-away git repo used to force-push the branch.
        for child in OUTPUT.iterdir():
            if child.name == ".git":
                continue
            if child.is_dir():
                shutil.rmtree(child, ignore_errors=True)
            else:
                child.unlink(missing_ok=True)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    # GitHub Pages runs Jekyll by default, which silently drops folders starting with "_" (demo/_framework).
    (OUTPUT / ".nojekyll").write_text("", encoding="utf-8")
    for asset in ("fonts.css", "portal.css", "favicon.svg"):
        shutil.copy2(WEB / "wwwroot" / asset, OUTPUT / asset)
    shutil.copytree(WEB / "wwwroot" / "fonts", OUTPUT / "fonts")

    if args.demo_source:
        demo_src = (ROOT / args.demo_source).resolve()
        if demo_src.exists():
            def ignore_precompressed(_dir: str, names: list[str]) -> set[str]:
                return {n for n in names if n.endswith((".br", ".gz"))}
            shutil.copytree(demo_src, OUTPUT / "demo", ignore=ignore_precompressed)

    prices = load_prices()
    download_src = (ROOT / args.download_source).resolve()
    files = release_files(download_src, args.tag) if download_src.exists() else []
    if files:
        cards, new_feed = release_cards(files, args.tag, args.release_notes)
        if existing_feed_payload and existing_feed_payload.get("releases"):
            new_keys = {(item["platform"], item["role"]) for item in new_feed}
            feed = [item for item in existing_feed_payload["releases"]
                    if (item.get("platform"), item.get("role")) not in new_keys] + new_feed
            role_order = {"local": 0, "lan-server": 1, "lan-client": 2}
            feed.sort(key=lambda item: (item["platform"] != "windows",
                                        role_order.get(item["role"], 99)))
            cards = release_cards_from_feed(feed, args.tag)
        else:
            feed = new_feed
        generated_at = datetime.now(timezone.utc).isoformat()
    elif existing_feed_payload and existing_feed_payload.get("releases"):
        feed = existing_feed_payload["releases"]
        cards = release_cards_from_feed(feed, args.tag)
        generated_at = existing_feed_payload.get("generatedAtUtc") or datetime.now(timezone.utc).isoformat()
    else:
        cards, feed = "", []
        generated_at = datetime.now(timezone.utc).isoformat()
    cards = preserve_windows_update_cards(existing_download_html, cards)

    (OUTPUT / "releases").mkdir()
    (OUTPUT / "releases" / "latest.json").write_text(
        json.dumps({"generatedAtUtc": generated_at, "releases": feed},
                   ensure_ascii=False, indent=2), encoding="utf-8")

    write("index.html", layout("ORKOI — Thu ngân cho Windows", """<div class="portal-page portal-main-home">
        <div class="portal-hero-grid">
            <div>
                <p class="portal-section-kicker">Offline-first · Windows &amp; Android</p>
                <h1 class="portal-hero-title">Bán hàng gọn gàng. <em>Dữ liệu ở lại quán.</em></h1>
                <p class="portal-hero-lede">Gọi món, tính tiền, in hóa đơn, quản lý ca và nối máy phụ trong mạng LAN nội bộ. Dữ liệu lưu tại máy quán; bạn chủ động sao lưu và khôi phục bất kỳ lúc nào.</p>
                <div class="portal-actions"><a class="ui-btn" href="demo/">Dùng thử trên web</a>
                <a class="ui-btn ui-btn-outline" href="download.html">Tải về &amp; cài đặt</a>
                <a class="ui-btn ui-btn-outline" href="pricing.html">Xem bảng giá</a></div>
                <div class="portal-hero-stats">
                    <div class="portal-stat-box"><span class="portal-stat-value">100% local</span><span class="portal-stat-label">Mất mạng vẫn bán bình thường</span></div>
                    <div class="portal-stat-box"><span class="portal-stat-value">1 lần bấm</span><span class="portal-stat-label">Cài trên Windows hoặc Android</span></div>
                    <div class="portal-stat-box"><span class="portal-stat-value">LAN nội bộ</span><span class="portal-stat-label">Máy chủ và máy phụ tại quán</span></div>
                </div>
            </div>
            <aside class="portal-receipt-card" aria-label="Minh họa phiếu bán hàng trong ứng dụng ORKOI POS">
                <h2 class="portal-receipt-title">Hóa đơn · ORD-261210-002</h2>
                <div class="ui-alert ui-alert-positive"><div class="ui-alert-title">Đã thanh toán</div></div>
                <div class="portal-kv-box">
                    <div class="portal-kv-row"><span class="portal-kv-label">Thời gian</span><span class="portal-kv-value">10:49 · 12/12/2026</span></div>
                    <div class="portal-kv-row"><span class="portal-kv-label">Thu ngân</span><span class="portal-kv-value">Quản trị ca sáng</span></div>
                </div>
                <p class="portal-section-kicker">Chi tiết món · 5 món</p>
                <div class="portal-item-card"><span class="portal-qty-chip">5</span><div class="portal-item-body">
                    <div class="portal-item-head"><span>Trà Sữa Nhãn Sen</span><span class="portal-mono">385.000 đ</span></div>
                    <div class="portal-item-sub">Size XL +10.000 đ · Ít đá · Trân châu đen +7.000 đ</div></div></div>
                <div class="portal-kv-box">
                    <div class="portal-kv-row"><span class="portal-kv-label">Thuế VAT 10%</span><span class="portal-kv-value">38.500 đ</span></div>
                    <div class="portal-kv-divider"></div>
                    <div class="portal-kv-row"><span class="portal-kv-total-label">Gross sale</span><span class="portal-kv-total-value">423.500 đ</span></div>
                </div>
                <p class="portal-muted portal-small-note">Dữ liệu minh họa · đúng giao diện ORKOI POS</p>
            </aside>
        </div>
        <section class="portal-band" aria-labelledby="highlights-title">
            <p class="portal-section-kicker">Vận hành thật tại quán</p>
            <h2 id="highlights-title">Ba việc ORKOI làm gọn cho một ca bán.</h2>
            <div class="portal-feature-list">
                <div class="portal-feature-item"><span class="portal-feature-index">01</span><h3>Bán tại quầy, rõ từng món</h3><p>Gọi món, tùy chọn topping, giảm giá, tách hoặc gộp bill, in hóa đơn và tem ly trên cùng một màn hình.</p></div>
                <div class="portal-feature-item"><span class="portal-feature-index">02</span><h3>Nối máy phụ trong mạng LAN</h3><p>Thêm máy tính bảng hoặc điện thoại Android làm máy phụ, nối trực tiếp vào máy chủ của quán.</p></div>
                <div class="portal-feature-item"><span class="portal-feature-index">03</span><h3>Chủ động dữ liệu và cập nhật</h3><p>Sao lưu cục bộ thành file <code>.bbbackup</code>; cập nhật bản mới ngay trong ứng dụng.</p></div>
            </div>
            <div class="portal-cta-band"><div><h2>Cài trong vài phút, bán trong ngày.</h2>
            <p>Chọn đúng nền tảng và vai trò của máy. Hướng dẫn từng bước có sẵn cho cả Windows và Android.</p></div>
            <div class="portal-actions portal-cta-actions"><a class="ui-btn" href="download.html">Tải bộ cài</a>
            <a class="ui-btn ui-btn-outline" href="install.html">Xem hướng dẫn</a></div></div>
        </section>
    </div>"""))

    write("pricing.html", layout("Bảng giá · ORKOI", f"""<div class="portal-page">
        <header class="portal-page-heading">
            <p class="portal-section-kicker">Giá niêm yết</p>
            <h1>Bảng giá rõ ràng.</h1>
            <p>Chọn gói theo việc quán cần làm. Giá phần mềm không gồm máy in, phần cứng hoặc dịch vụ cài đặt. Trang này là bản công khai trên GitHub Pages; đơn hàng và licence được tạo trên máy chủ licence.</p>
        </header>
        <section class="portal-page-section" aria-labelledby="software-pricing-title">
            <p class="portal-section-kicker">Gói phần mềm</p>
            <h2 id="software-pricing-title">Thuê bao theo tháng</h2>
            <div class="portal-plan-grid">{plan_cards(prices, "monthly")}</div>
        </section>
        <section class="portal-page-section" aria-labelledby="yearly-pricing-title">
            <p class="portal-section-kicker">Trả cả năm</p>
            <h2 id="yearly-pricing-title">Thuê bao theo năm</h2>
            <div class="portal-plan-grid">{plan_cards(prices, "yearly")}</div>
        </section>
        <div class="portal-page-note"><p>Giá hiển thị bằng VND. Kỳ năm tính theo giá năm; số tiền cuối cùng được chốt trước khi thanh toán.</p></div>
    </div>"""))

    write("download.html", layout("Tải và cài ORKOI", f"""<div class="portal-page">
        <header class="portal-page-heading">
            <p class="portal-section-kicker">Bộ cài chính thức</p>
            <h1>Tải và cài ORKOI.</h1>
            <p>Chọn đúng thiết bị và vai trò tại quán. Bộ cài nằm trong GitHub Release mới nhất của kho mã; tệp tải về kèm SHA-256 trong ghi chú phát hành.</p>
            <div class="ui-alert ui-alert-positive" role="status"><div class="ui-alert-title">Bản dựng {html.escape(args.tag)}</div>
            <div class="ui-alert-description">Bản dựng CI: Windows chưa ký số, Android ký bằng khóa debug. Không phải bản phát hành chính thức.</div></div>
        </header>
        {cards or '<div class="ui-alert"><div class="ui-alert-title">Chưa có tệp cài nào</div><div class="ui-alert-description">Lần dựng này không tạo ra tệp .exe, .zip hay .apk.</div></div>'}
        <div class="portal-page-note"><p>Nếu Windows SmartScreen cảnh báo bản chưa ký số, chọn <strong>More info</strong> → <strong>Run anyway</strong>. Hướng dẫn từng bước ở <a href="install.html">trang cài đặt</a>.</p></div>
    </div>"""))

    write("install.html", layout("Hướng dẫn cài đặt ORKOI", """<div class="portal-page">
        <header class="portal-page-heading">
            <p class="portal-section-kicker">Thiết lập ban đầu</p>
            <h1>Cài đặt tại quán.</h1>
            <p>Tải bộ cài từ <a href="download.html">trang Tải về</a> trên chính máy Windows hoặc Android của quán, rồi làm lần lượt các bước dưới đây.</p>
        </header>
        <div class="ui-card"><div class="ui-card-header">
            <p class="portal-section-kicker">Trước khi bán ca thật</p>
            <h3 class="ui-card-title">Bảy bước trên máy tính tiền và máy phụ</h3></div>
            <div class="ui-card-body"><div class="portal-step-list">
                <div class="portal-step-item"><span class="portal-qty-chip">1</span><div>Vào <a href="download.html"><strong>Tải về</strong></a>, chọn đúng nền tảng và vai trò.</div></div>
                <div class="portal-step-item"><span class="portal-qty-chip">2</span><div>Trên <strong>Windows</strong>: mở file <code>.exe</code> vừa tải và làm theo bộ cài.</div></div>
                <div class="portal-step-item"><span class="portal-qty-chip">3</span><div>Trên <strong>Android</strong>: mở file <code>.apk</code>, cho phép cài từ trình duyệt rồi bấm <strong>Cài đặt</strong>.</div></div>
                <div class="portal-step-item"><span class="portal-qty-chip">4</span><div>Mở phần mềm, tạo tài khoản quản trị đầu tiên và đăng nhập. Máy phụ thì ghép tới máy chủ LAN.</div></div>
                <div class="portal-step-item"><span class="portal-qty-chip">5</span><div>Thiết lập thực đơn, VAT, bàn/khu vực, máy in và két tiền theo quán.</div></div>
                <div class="portal-step-item"><span class="portal-qty-chip">6</span><div>Mở <strong>Sao lưu &amp; khôi phục</strong> và bật lịch sao lưu ra ngoài ổ dữ liệu.</div></div>
                <div class="portal-step-item"><span class="portal-qty-chip">7</span><div>Khi có bản mới: <strong>Hỗ trợ &amp; chẩn đoán → Kiểm tra bản mới → Cập nhật ngay</strong>.</div></div>
            </div></div></div>
        <div class="portal-page-section portal-grid portal-grid-2">
            <div class="ui-alert ui-alert-positive"><div class="ui-alert-title">Bán tiền mặt khi mất mạng</div>
            <div class="ui-alert-description">Dữ liệu bán hàng và bản sao lưu nằm tại quán. Chỉ giao dịch QR cần mạng.</div></div>
            <div class="ui-alert"><div class="ui-alert-title">Thử thiết bị bằng phiếu TEST</div>
            <div class="ui-alert-description">Trang <strong>Hỗ trợ &amp; chẩn đoán</strong> có nút thử máy in, két tiền và mạng trước khi mở ca.</div></div>
        </div>
        <div class="portal-actions"><a class="ui-btn" href="download.html">Đến trang Tải về</a>
        <a class="ui-btn ui-btn-outline" href="contact.html">Hỗ trợ</a></div>
    </div>"""))

    write("contact.html", layout("Hỗ trợ · ORKOI", """<div class="portal-page">
        <header class="portal-page-heading">
            <p class="portal-section-kicker">Kênh hỗ trợ</p>
            <h1>Cần hỗ trợ?</h1>
            <p>Liên hệ qua kênh được cấp khi mua licence. Gửi mã đơn hoặc mã lỗi; không gửi mật khẩu, OTP hay dữ liệu khách hàng.</p>
        </header>
        <div class="portal-grid portal-grid-2">
            <div class="ui-card"><div class="ui-card-header"><h3 class="ui-card-title">Vấn đề về đơn hàng</h3>
            <div class="ui-card-description">Gửi mã đơn POS-XXXXXX cùng số điện thoại đã đăng ký khi mua.</div></div></div>
            <div class="ui-card"><div class="ui-card-header"><h3 class="ui-card-title">Vấn đề trên máy tính tiền</h3>
            <div class="ui-card-description">Ghi lại phiên bản ứng dụng, mã lỗi và tình trạng thiết bị. Không xóa database trước khi sao lưu.</div></div></div>
        </div>
        <div class="portal-page-note"><p><strong>Khi thay máy:</strong> chuẩn bị License ID và Device ID cũ/mới. Yêu cầu reset được xử lý qua kênh hỗ trợ đã cấp.</p>
        <p>Trang tài khoản, tra cứu đơn và tải licence cần máy chủ licence (ứng dụng ASP.NET), không chạy trên GitHub Pages.</p></div>
    </div>"""))

    write("404.html", layout("Không tìm thấy trang · ORKOI", """<div class="portal-page portal-page-narrow">
        <header class="portal-page-heading"><p class="portal-section-kicker">404</p>
        <h1>Trang này không còn.</h1><p>Đường dẫn có thể đã đổi khi website chuyển sang bản công khai tĩnh.</p></header>
        <div class="portal-actions"><a class="ui-btn" href="./">Về trang chủ</a>
        <a class="ui-btn ui-btn-outline" href="download.html">Tải bộ cài</a></div>
    </div>"""))

    print(f"pages written to {OUTPUT}: {len(list(OUTPUT.rglob('*')))} files, {len(feed)} feed entries")


if __name__ == "__main__":
    main()
