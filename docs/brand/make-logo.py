# Builds logo mock-ups: the fan of 3â™£ 7â™¦ Kâ™  drawn like the in-game cards, with and without the table piles.
import pathlib, re
# Run: python docs/brand/make-logo.py. It writes the SVGs to docs/brand/out; the PNGs (app icon, splash, 512 px store
# icon) are screenshots of launcher-render.html, splash-render.html and icon-render.html taken with headless Edge:
#   msedge --headless=new --screenshot=out.png --window-size=1024,1024 [--default-background-color=00000000] <page>
# The app uses: wwwroot/images/icon.svg + banner.svg, Resources/AppIcon/appicon.png (launcher.svg rendered) and
# Resources/Splash/splash.png (splash.svg rendered, transparent).
OUT = pathlib.Path(__file__).parent / "out"
OUT.mkdir(exist_ok=True)
INK, RED, BLUE, GOLD, WOOD, SKIN, CREAM, FRAME = "#1d2124", "#c23b3f", "#2f4f8f", "#efbd4a", "#8a5a2b", "#f2d3b3", "#f7f4ec", "#f2e6c8"
FELT, FELT_DEEP = "#17483a", "#0b2a22"
FONT = "font-family=\"'Barlow Condensed','Arial Narrow',Arial,sans-serif\" font-weight=\"700\""
SYM = {"C": "â™£", "D": "â™¦", "S": "â™ ", "H": "â™¥"}

# The in-game king, one half (40 x 50), copied from CourtFigure.razor with Kâ™  colours.
def king_half(robe=BLUE, accent=RED, hair="#3a2a1e", mark="â™ ", mark_ink=INK):
    return f'''
  <line x1="7" y1="10" x2="7" y2="50" stroke="{WOOD}" stroke-width="1.4"/>
  <circle cx="7" cy="9" r="1.9" fill="{GOLD}" stroke="{WOOD}" stroke-width="0.4"/>
  <path d="M3 50 L3 36 Q9 27 20 26.5 Q31 27 37 36 L37 50 Z" fill="{robe}"/>
  <path d="M15 27 L20 37 L25 27 Z" fill="{accent}"/>
  <path d="M3 40 Q20 46 37 40 L37 43.5 Q20 49.5 3 43.5 Z" fill="{GOLD}"/>
  <path d="M13.5 21 Q20 34 26.5 21 Z" fill="{hair}"/>
  <circle cx="20" cy="18" r="7" fill="{SKIN}"/>
  <path d="M15.5 23 Q20 26 24.5 23" fill="none" stroke="{hair}" stroke-width="1.2"/>
  <circle cx="17.5" cy="17" r="0.85" fill="{INK}"/>
  <circle cx="22.5" cy="17" r="0.85" fill="{INK}"/>
  <path d="M13 12 L13 3 L16.5 8 L20 1.5 L23.5 8 L27 3 L27 12 Z" fill="{GOLD}" stroke="{WOOD}" stroke-width="0.6"/>
  <circle cx="20" cy="8.6" r="1.2" fill="{accent}"/>
  <text x="33" y="11" font-size="8" text-anchor="middle" fill="{mark_ink}" {FONT}>{mark}</text>'''

def court():   # the framed, double-ended portrait, placed on a 60 x 88 card as the app places it
    half = king_half()
    return f'''<g transform="translate(-14.4 -104) scale(0.72)">
  <rect x="0.4" y="0.4" width="39.2" height="99.2" rx="2.2" fill="{FRAME}" stroke="{INK}" stroke-width="0.6"/>
  <g>{half}</g><g transform="rotate(180 20 50)">{half}</g>
  <line x1="0.4" y1="50" x2="39.6" y2="50" stroke="{INK}" stroke-width="0.4"/></g>'''

def card(rank, suit, red=False):
    """A card face like the app's: corner index at both ends, a big suit in the middle (or the king's portrait).
    Card box: x -30..30, y -112..-24."""
    ink = RED if red else INK
    s = SYM[suit]
    corner = f'<text x="0" y="0" font-size="18.6" text-anchor="middle" fill="{ink}" {FONT}>{rank}</text><text x="0" y="12" font-size="13" text-anchor="middle" fill="{ink}" {FONT}>{s}</text>'
    middle = court() if rank == "K" else f'<text x="0" y="-58" font-size="30" text-anchor="middle" fill="{ink}" {FONT}>{s}</text>'
    return f'''<g>
  <rect x="-30" y="-112" width="60" height="88" rx="6" fill="{CREAM}" stroke="{INK}" stroke-width="0.8"/>
  {middle}
  <g transform="translate(-23.2 -93.5)">{corner}</g>
  <g transform="translate(23.2 -42.5) rotate(180)">{corner}</g>
</g>'''

def fan():
    return f'''<g transform="rotate(-16)">{card("3","C")}</g>
<g>{card("7","D",True)}</g>
<g transform="rotate(16)">{card("K","S")}</g>'''

BACK = f'''<pattern id="stripes" width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
  <rect width="6" height="6" fill="#7a2632"/><rect width="3" height="6" fill="#6a1f2a"/></pattern>'''

def back(x, y):   # a card back, 60 x 88, top-left at (x, y)
    return f'<rect x="{x}" y="{y}" width="60" height="88" rx="6" fill="url(#stripes)" stroke="{CREAM}" stroke-width="3"/>'

def piles():
    """Draw pile (stacked backs), play pile (a fanned 9 and 8) and burnt pile (dashed, with a count), drawn in card
    units and laid out as a row behind the fan, dimmed so the fan stays the subject."""
    draw = back(-4, -4) + back(-2, -2) + back(0, 0)
    play = f'<g transform="translate(22 112) rotate(-5)">{card("5","H",True)}</g><g transform="translate(38 112) rotate(4)">{card("9","S")}</g>'
    burn = f'<rect x="0" y="0" width="60" height="88" rx="6" fill="none" stroke="#ecf4ee" stroke-opacity="0.35" stroke-width="2.5" stroke-dasharray="7 6"/><text x="30" y="56" font-size="30" text-anchor="middle" fill="#ecf4ee" fill-opacity="0.45" {FONT}>12</text>'
    return f'''<g transform="translate(512 300) scale(3.4)">
  <g transform="translate(-130 -44)">{draw}</g>
  <g transform="translate(-30 -44)">{play}</g>
  <g transform="translate(70 -44)">{burn}</g>
</g>
<rect width="1024" height="1024" fill="{FELT_DEEP}" opacity="0.22"/>'''

def icon(with_piles=False):
    bg = f'<radialGradient id="felt" cx="50%" cy="38%" r="75%"><stop offset="0" stop-color="#1d5444"/><stop offset="1" stop-color="{FELT}"/></radialGradient>'
    fan_tf = 'translate(512 1330) scale(8.0)' if with_piles else 'translate(512 1280) scale(8.249)'
    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1024 1024" width="1024" height="1024">
<defs>{BACK}{bg}<clipPath id="tile"><rect width="1024" height="1024"/></clipPath></defs>
<g clip-path="url(#tile)">
<rect width="1024" height="1024" fill="url(#felt)"/>
{piles() if with_piles else ""}
<g transform="{fan_tf}">{fan()}</g>
</g></svg>'''

(OUT / "logo-b-app-cards.svg").write_text(icon(False), encoding="utf-8")
(OUT / "logo-c-with-piles.svg").write_text(icon(True), encoding="utf-8")

def tile(name, label):
    return f'''<figure><img src="{name}" width="300" height="300" class="big">
<div class="small"><img src="{name}" width="96" height="96"><img src="{name}" width="48" height="48"></div>
<figcaption>{label}</figcaption></figure>'''
html = f'''<!doctype html><meta charset="utf-8"><style>
body{{margin:0;padding:28px;background:#0e1116;color:#e8edf2;font:600 18px Segoe UI,sans-serif;display:flex;gap:36px}}
figure{{margin:0;display:flex;flex-direction:column;align-items:center;gap:14px}}
.big{{border-radius:66px}} .small{{display:flex;align-items:center;gap:18px}} .small img{{border-radius:22%}}
</style>
{tile("logo-a-current.svg","A Â· Current")}{tile("logo-b-app-cards.svg","B Â· App cards, app king")}{tile("logo-c-with-piles.svg","C Â· B with the table piles")}'''
(OUT / "compare.html").write_text(html, encoding="utf-8")
print("ok")

# ---------- final files for option C ----------
logo = icon(True).replace('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1024 1024" width="1024" height="1024">',
    '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1024 1024" width="1024" height="1024">\n<title>Oh Sheet! app icon</title>\n'
    '<!-- A fan of 3â™£, 7â™¦ and Kâ™  drawn like the in-game cards (the king is the game\'s Kâ™  portrait), in front of the\n'
    '     draw, play and burnt piles. Full-bleed square: iOS and Android apply their own rounded mask.\n'
    '     Generated together with appicon.png and splash.png; edit all three together. -->', 1)
(OUT / "icon.svg").write_text(logo, encoding="utf-8")

# Splash: the same picture with no background, over the app's felt colour.
splash = icon(True).replace('<rect width="1024" height="1024" fill="url(#felt)"/>', '').replace(f'<rect width="1024" height="1024" fill="{FELT_DEEP}" opacity="0.22"/>', '')
(OUT / "splash.svg").write_text(splash, encoding="utf-8")
for name in ("icon", "splash"):
    (OUT / f"{name}-render.html").write_text(f'<!doctype html><meta charset="utf-8"><style>html,body{{margin:0;background:transparent}}img{{display:block}}</style><img src="{name}.svg" width="1024" height="1024">', encoding="utf-8")

# Banner: same layout as before, with the new fan.
banner = f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 600 150" width="1200" height="300">
  <title>Oh Sheet! Last one holding cards loses</title>
  <style>
    .w {{ font-family: 'Barlow Condensed', 'Arial Narrow', sans-serif; font-weight: 700; text-anchor: start; }}
    .c {{ font-family: 'Barlow Condensed', 'Arial Narrow', sans-serif; font-weight: 600; text-anchor: start; }}
  </style>
  <defs>
    <clipPath id="banner"><rect width="600" height="150" rx="16"/></clipPath>
    <!-- Same fan as icon.svg: 3â™£, 7â™¦ and Kâ™  drawn like the in-game cards, around a pivot at (0,0). -->
    <g id="fan">{fan()}</g>
  </defs>
  <g clip-path="url(#banner)">
    <rect width="600" height="150" fill="#17483a"/>
    <g transform="translate(474 226) scale(1.8)"><use href="#fan"/></g>
  </g>
  <text class="w" x="32" y="84" font-size="82" textLength="330" lengthAdjust="spacing" fill="#f7f4ec">OH SHEET<tspan fill="#efbd4a">!</tspan></text>
  <text class="c" x="34" y="120" font-size="22" textLength="326" lengthAdjust="spacing" fill="#efbd4a">LAST ONE HOLDING CARDS LOSES</text>
</svg>
'''
(OUT / "banner.svg").write_text(banner, encoding="utf-8")
print("final files ok")

# ---------- launcher icon: the same picture, pulled into Android's safe area ----------
# Launchers show only the middle 72 of 108 units (a circle or squircle), so the piles and the fan sit inside it;
# the felt runs full-bleed behind.
def launcher(pile_y=345, pile_scale=1.95, fan_y=1110, fan_scale=5.6):
    p = piles().replace('translate(512 300) scale(3.4)', f'translate(512 {pile_y}) scale({pile_scale})')
    p = p.replace(f'<rect width="1024" height="1024" fill="{FELT_DEEP}" opacity="0.22"/>', '')
    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1024 1024" width="1024" height="1024">
<defs>{BACK}<clipPath id="tile"><rect width="1024" height="1024"/></clipPath></defs>
<g clip-path="url(#tile)"><rect width="1024" height="1024" fill="{FELT}"/>{p}
<g transform="translate(512 {fan_y}) scale({fan_scale})">{fan()}</g></g></svg>'''
(OUT / "launcher.svg").write_text(launcher(), encoding="utf-8")
(OUT / "launcher-render.html").write_text('<!doctype html><meta charset="utf-8"><style>html,body{margin:0}img{display:block}</style><img src="launcher.svg" width="1024" height="1024">', encoding="utf-8")
# Preview: full square, then as a circle (the tightest common mask), at 300, 96 and 48 px.
(OUT / "launcher-preview.html").write_text('''<!doctype html><meta charset="utf-8"><style>
body{margin:0;padding:24px;background:#e9ecef;display:flex;gap:28px;align-items:center;font:600 15px Segoe UI}
.m{border-radius:50%;object-fit:cover;object-position:center}
.box{width:300px;height:300px;border-radius:50%;overflow:hidden;position:relative}
.box img{position:absolute;width:450px;height:450px;left:-75px;top:-75px}
.s{width:96px;height:96px}.s img{width:144px;height:144px;left:-24px;top:-24px}
.t{width:48px;height:48px}.t img{width:72px;height:72px;left:-12px;top:-12px}
</style>
<img src="launcher.svg" width="300" height="300" style="outline:2px dashed #888">
<div class="box"><img src="launcher.svg"></div>
<div class="box s"><img src="launcher.svg"></div>
<div class="box t"><img src="launcher.svg"></div>''', encoding="utf-8")
print("launcher ok")

