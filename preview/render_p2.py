# Layout reconstruction of Entry Plus page 2 (sizes, colours and texts of the C# code) for a preview: Wine does not run here.
from PIL import Image, ImageDraw, ImageFont
import sys
F = "/usr/share/fonts/truetype/dejavu/"
body = ImageFont.truetype(F + "DejaVuSans.ttf", 13); small = ImageFont.truetype(F + "DejaVuSans.ttf", 12)
bold = ImageFont.truetype(F + "DejaVuSans-Bold.ttf", 13); head = ImageFont.truetype(F + "DejaVuSans-Bold.ttf", 19)
mono = ImageFont.truetype(F + "DejaVuSansMono.ttf", 12)
C = dict(Back=(20, 23, 28), Panel=(28, 33, 40), Field=(36, 42, 51), Border=(55, 63, 75), Text=(230, 232, 235), Dim=(154, 164, 178),
         Accent=(45, 127, 249), Good=(63, 185, 80), Warn=(210, 153, 34), Hover=(33, 39, 47))
logo = Image.open("/home/claude/entry-plus/src/EntryPlus/Assets/EntryPlus.png").convert("RGBA")
W, H = 1400, 1000
im = Image.new("RGB", (W, H + 32), C["Back"]); d = ImageDraw.Draw(im)
def rr(box, r, fill, out=None): d.rounded_rectangle(box, r, fill=fill, outline=out)
def wrap(x, y, w, text, font, col, lh=19):
    for para in text.split("\n"):
        line = ""
        for word in para.split(" "):
            t = (line + " " + word).strip()
            if d.textlength(t, font=font) > w and line: d.text((x, y), line, font=font, fill=col); y += lh; line = word
            else: line = t
        d.text((x, y), line, font=font, fill=col); y += lh
    return y
def button(x, y, text, primary=False):
    w = max(120, int(d.textlength(text, font=bold)) + 32)
    rr((x, y, x + w, y + 36), 8, C["Accent"] if primary else C["Panel"], None if primary else C["Border"])
    d.text((x + w / 2, y + 18), text, font=bold, fill=C["Text"], anchor="mm"); return x + w + 12
def check(x, y, text, on):
    d.rectangle((x, y + 3, x + 13, y + 16), outline=C["Text"], fill=C["Field"])
    if on: d.line((x + 3, y + 10, x + 6, y + 13, x + 11, y + 5), fill=C["Text"], width=2)
    d.text((x + 20, y + 2), text, font=body, fill=C["Text"]); return x + 20 + d.textlength(text, font=body) + 18
# title bar
d.rectangle((0, 0, W, 32), fill=(32, 32, 32)); d.text((40, 16), "Entry Plus 1.0.4", font=small, fill=C["Text"], anchor="lm")
im.paste(logo.resize((18, 18)), (12, 7), logo.resize((18, 18)))
for i, s in enumerate(["✕", "☐", "—"]): d.text((W - 23 - i * 46, 16), s, font=body, fill=C["Text"], anchor="mm")
o = 32
d.rectangle((0, o, W, o + 74), fill=C["Panel"]); im.paste(logo.resize((50, 50)), (18, o + 12), logo.resize((50, 50)))
d.text((80, o + 12), "Entry Plus", font=head, fill=C["Text"])
d.text((80, o + 44), "1.0.4  by DeathWalkeR", font=small, fill=C["Dim"])
tl = 78 + max(d.textlength("Entry Plus", font=head), d.textlength("1.0.4  by DeathWalkeR", font=small)) + 40
d.text((tl, o + 18), "BMW / MINI EntryNav2 (Entry Evo) - Android Auto di Jiraiya43 e CarPlay, via cavo ENET", font=small, fill=C["Dim"])
x = W - 18
for t in ["Aggiornamenti", "English"]:
    w = max(110, int(d.textlength(t, font=bold)) + 32); x -= w; rr((x, o + 18, x + w, o + 56), 8, C["Panel"], C["Border"])
    d.text((x + w / 2, o + 37), t, font=bold, fill=C["Text"], anchor="mm"); x -= 12
o += 77
tiles = [("Rete", "169.254.214.33", "Good"), ("Testata", "EntryNav2 202402191339\ntelaio WMWXR31060TEST123", "Good"), ("SSH", "collegato a 169.254.1.0", "Good"),
         ("Android Auto", "non installato", "Dim"), ("Online (Jiraiya43)", "1.0.0", "Accent")]
share = [17, 26, 17, 22, 18]; x = 18; tw = W - 26
for (t, v, c), s in zip(tiles, share):
    w = tw * s / 100 - 10
    rr((x, o + 14, x + w, o + 84), 8, C["Panel"], C["Border"]); d.rounded_rectangle((x, o + 14, x + 4, o + 84), 3, fill=C[c])
    d.text((x + 14, o + 22), t, font=small, fill=C["Dim"]); wrap(x + 14, o + 40, w - 20, v, bold, C["Text"], 17); x += w + 10
o += 96
logH = 190; by = H + 32 - logH - 8
# nav
d.rectangle((0, o, 272, by), fill=C["Panel"])
nav = ["Collegamento", "Installa / aggiorna", "Preferenze", "Diagnostica", "Riavvio e rimozione", "Aggiornamenti", "SSH: stato e chiusura"]
y = o + 14
for i, n in enumerate(nav):
    sel = i == 1
    rr((12, y, 260, y + 48), 8, C["Hover"] if sel else C["Panel"], C["Accent"] if sel else None)
    if sel: d.rounded_rectangle((12, y, 16, y + 48), 3, fill=C["Accent"])
    rr((26, y + 12, 50, y + 36), 6, C["Accent"] if sel else C["Field"]); d.text((38, y + 24), str(i + 1), font=bold, fill=C["Text"], anchor="mm")
    d.text((62, y + 24), n, font=bold if sel else body, fill=C["Text"], anchor="lm"); y += 54
# page
px, pr = 272 + 26, W - 26; y = o + 14
d.text((px, y), "Installa / aggiorna Android Auto e CarPlay", font=head, fill=C["Text"]); y += 32
y = wrap(px, y, pr - px, "Android Auto, CarPlay o tutti e due, con un solo pulsante e un solo riavvio. Android Auto: release e pre-release di Jiraiya43/EntryNav2-Android-Auto, come la sua INSTALLATION.md: SHA-256 di GitHub e del .sha256, archivio in /tmp, md5sum -c, controllo delle librerie, aa-supervisor --compat (nessuna riga @block), copia di quanto c'e' adesso sul PC, poi / in scrittura solo durante la copia e rilettura md5sum -c; va fermato prima dal suo menu dell'iDrive. CarPlay via cavo (entry_carplay, GPL-3.0): controllo del chip Apple, / in scrittura solo durante la copia, rilettura md5; parte da solo quando colleghi l'iPhone.", body, C["Dim"]) + 14
cardB = by - 70
rr((px, y, pr, cardB), 10, C["Panel"], C["Border"])
cx = px + 16; cy = y + 14
x = check(cx, cy, "Android Auto (versione scelta qui sotto)", True); check(x, cy, "CarPlay via cavo (incluso in Entry Plus)", True); cy += 28
x = check(cx, cy, "Icona originale di Android Auto nel menu Media", True); check(x, cy, "Auto MINI (icona MINI in CarPlay; altrimenti BMW)", False); cy += 28
check(cx, cy, "Mostra anche le pre-release (provate solo su PC e QEMU finche' non diventano release)", True); cy += 34
listB = cy + 150
d.rectangle((cx, cy, pr - 16, listB), fill=C["Field"], outline=C["Border"])
cols = [("Versione", 170), ("Tipo", 110), ("Data (UTC)", 140), ("Archivio", 330)]
x = cx + 8
for t, w in cols: d.text((x, cy + 6), t, font=bold, fill=C["Dim"]); x += w
rows = [("1.0.0", "release", "2026-12-08 06:20", "entrynav2-android-auto-1.0.0-armhf.tar  (1020 KB)", True),
        ("0.13.0-rc.10", "pre-release", "2026-12-01 18:02", "entrynav2-android-auto-0.13.0-rc.10-armhf.tar  (1014 KB)", False),
        ("0.13.0-rc.9", "pre-release", "2026-11-28 21:40", "entrynav2-android-auto-0.13.0-rc.9-armhf.tar  (1012 KB)", False)]
ry = cy + 28
for v, t, dt, a, sel in rows:
    if sel: d.rectangle((cx + 1, ry - 2, pr - 17, ry + 20), fill=C["Accent"])
    x = cx + 8
    for val, (_, w) in zip((v, t, dt, a), cols):
        d.text((x, ry), val, font=body, fill=C["Text"] if (sel or t == "release") else C["Warn"]); x += w
    ry += 24
cy = listB + 10
d.text((cx, cy), "Note di rilascio (Jiraiya43)", font=bold, fill=C["Dim"]); cy += 22
d.rectangle((cx, cy, pr - 16, cardB - 60), fill=C["Back"], outline=C["Border"])
wrap(cx + 8, cy + 6, pr - cx - 40, "1.0.0 - first release. Android Auto over the USB cable and wireless on EntryNav2 ...", mono, C["Text"], 17)
d.text((cx, cardB - 50), "Sulla testata: Android Auto non installato; CarPlay non installato", font=bold, fill=C["Text"])
d.text((cx, cardB - 26), "Copia per \"Ripristina precedente\": nessuna", font=small, fill=C["Dim"])
x = px; yb = cardB + 14
for t, p in [("Aggiorna elenco", False), ("Controlla compatibilita'", False), ("Installa / aggiorna", True), ("Archivio .tar locale...", False), ("Ripristina precedente", False)]:
    x = button(x, yb, t, p)
# log
rr((18, by + 8, W - 18, H + 32 - 14), 10, C["Panel"], C["Border"])
d.text((34, by + 22), "Registro completo", font=bold, fill=C["Dim"])
d.rectangle((34, by + 50, W - 34, H + 32 - 28), fill=C["Back"], outline=C["Border"])
for i, (t, c) in enumerate([("17:31:02  Collegato come root a 169.254.1.0", "Text"), ("17:31:03  Android Auto: non installato; CarPlay: non installato", "Text"),
                            ("17:31:05  Online: Android Auto 1.0.0 (release)", "Good")]):
    d.text((42, by + 56 + i * 17), t, font=mono, fill=C[c])
im.save(sys.argv[1])
