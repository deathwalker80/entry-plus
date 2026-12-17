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
d.rectangle((0, 0, W, 32), fill=(32, 32, 32)); d.text((40, 16), "Entry Plus 1.0.5", font=small, fill=C["Text"], anchor="lm")
im.paste(logo.resize((18, 18)), (12, 7), logo.resize((18, 18)))
for i, s in enumerate(["✕", "☐", "—"]): d.text((W - 23 - i * 46, 16), s, font=body, fill=C["Text"], anchor="mm")
o = 32
d.rectangle((0, o, W, o + 74), fill=C["Panel"]); im.paste(logo.resize((50, 50)), (18, o + 12), logo.resize((50, 50)))
d.text((80, o + 12), "Entry Plus", font=head, fill=C["Text"])
d.text((80, o + 44), "1.0.5  by DeathWalkeR", font=small, fill=C["Dim"])
tl = 78 + max(d.textlength("Entry Plus", font=head), d.textlength("1.0.5  by DeathWalkeR", font=small)) + 40
d.text((tl, o + 18), "BMW / MINI EntryNav2 (Entry Evo) - Android Auto di Jiraiya43 e CarPlay, via cavo ENET", font=small, fill=C["Dim"])
x = W - 18
for t in ["Aggiornamenti", "English"]:
    w = max(110, int(d.textlength(t, font=bold)) + 32); x -= w; rr((x, o + 18, x + w, o + 56), 8, C["Panel"], C["Border"])
    d.text((x + w / 2, o + 37), t, font=bold, fill=C["Text"], anchor="mm"); x -= 12
o += 77
tiles = [("Rete", "169.254.214.33", "Good"), ("Testata", "EntryNav2 202402191339\ntelaio WMWXR31060TEST123", "Good"), ("SSH", "collegato a 169.254.1.0", "Good"),
         ("Android Auto", "non installato", "Dim"), ("CarPlay", "non installato", "Dim"), ("Ultime versioni online", "Android Auto 1.0.0\nCarPlay 0.1.15", "Accent")]
share = [14, 22, 15, 16, 16, 17]; x = 18; tw = W - 26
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
d.text((px, y), "Installa Android Auto e CarPlay", font=head, fill=C["Text"]); y += 32
y = wrap(px, y, pr - px, "Spunta cosa installare (uno, l'altro o tutti e due), scegli la versione di ognuno e premi il pulsante blu: un solo riavvio alla fine. Android Auto come la sua INSTALLATION.md (SHA-256, md5sum -c, controllo delle librerie e aa-supervisor --compat, copia sul PC di quanto c'e' adesso; va fermato prima dal suo menu dell'iDrive). CarPlay (beta, solo testate senza Wi-Fi): controllo del chip Apple e di altri CarPlay, voce Apple CarPlay nel menu Media, dopo il riavvio controllo che l'iDrive resti su; parte da solo quando colleghi l'iPhone. Per tutti e due / e' in scrittura solo durante la copia e i file sono riletti.", body, C["Dim"]) + 14
cardB = by - 70
rr((px, y, pr, cardB), 10, C["Panel"], C["Border"])
cx = px + 16; cy = y + 14
check(cx, cy, "Mostra anche le pre-release (non ancora provate in auto)", True); cy += 32
colw = (pr - 16 - cx - 28) / 2
def column(x0, title, installed, c1, c2, rows, notes):
    yy = cy
    d.text((x0, yy), title, font=bold, fill=C["Accent"]); yy += 22
    d.text((x0, yy), installed, font=bold, fill=C["Text"]); yy += 24
    x = check(x0, yy, c1[0], c1[1])
    if isinstance(c2, tuple): check(x, yy, c2[0], c2[1]); yy += 28
    else: yy += 26; yy = wrap(x0, yy, colw, c2, small, C["Dim"]) + 6
    d.text((x0, yy), "Versione da installare:", font=bold, fill=C["Dim"]); yy += 22
    lb = yy + (150 if isinstance(c2, tuple) else 104)
    d.rectangle((x0, yy, x0 + colw, lb), fill=C["Field"], outline=C["Border"])
    xx = x0 + 8
    for t, w in [("Versione", 130), ("Tipo", 100), ("Data (UTC)", 135), ("Dimensione", 90)]:
        d.text((xx, yy + 6), t, font=bold, fill=C["Dim"]); xx += w
    ry = yy + 28
    for v, t, dt, sz, sel in rows:
        if sel: d.rectangle((x0 + 1, ry - 2, x0 + colw - 1, ry + 20), fill=C["Accent"])
        xx = x0 + 8
        for val, w in zip((v, t, dt, sz), (130, 100, 135, 90)):
            d.text((xx, ry), val, font=body, fill=C["Text"] if (sel or t == "release") else C["Warn"]); xx += w
        ry += 24
    yy = lb + 10
    d.text((x0, yy), "Note della versione scelta", font=bold, fill=C["Dim"]); yy += 22
    d.rectangle((x0, yy, x0 + colw, cardB - 34), fill=C["Back"], outline=C["Border"])
    wrap(x0 + 8, yy + 6, colw - 20, notes, mono, C["Text"], 17)
column(cx, "ANDROID AUTO  ·  Jiraiya43/EntryNav2-Android-Auto", "Sulla testata: non installato", ("Installa Android Auto", True), ("Icona a colori nel menu Media", True),
       [("1.0.0", "release", "2026-12-08 06:20", "1020 KB", True), ("0.13.0-rc.10", "pre-release", "2026-12-01 18:02", "1014 KB", False), ("0.13.0-rc.9", "pre-release", "2026-11-28 21:40", "1012 KB", False)],
       "1.0.0 - first release. Android Auto over the USB cable and wireless on EntryNav2 ...")
column(cx + colw + 28, "CARPLAY VIA CAVO (BETA)  ·  deathwalker80/entry-carplay", "Sulla testata: non installato", ("Installa CarPlay", True),
       "Beta: provato su una EntryEvo BMW da 6.5\" senza Wi-Fi al banco e in una BMW X1 F48; non ancora su una MINI. Marca e schermo letti dalla codifica dell'iDrive.",
       [("0.1.15", "release", "2026-12-17 21:30", "1360 KB", True), ("0.0.17", "pre-release", "2026-12-10 16:20", "1181 KB", False)],
       "Wired CarPlay for the BMW / MINI EntryNav2 (EntryEvo) without Wi-Fi, beta: the Apple CarPlay row in the Media menu ...")
d.text((cx, cardB - 26), "Copia per \"Ripristina precedente\": nessuna", font=small, fill=C["Dim"])
x = px; yb = cardB + 14
for t, p in [("Installa Android Auto 1.0.0 e CarPlay 0.1.15", True), ("Aggiorna elenchi", False), ("Controlla compatibilita'", False), ("Android Auto da .tar locale...", False), ("Ripristina Android Auto precedente", False)]:
    x = button(x, yb, t, p)
# log
rr((18, by + 8, W - 18, H + 32 - 14), 10, C["Panel"], C["Border"])
d.text((34, by + 22), "Registro completo", font=bold, fill=C["Dim"])
d.rectangle((34, by + 50, W - 34, H + 32 - 28), fill=C["Back"], outline=C["Border"])
for i, (t, c) in enumerate([("17:31:02  Collegato come root a 169.254.1.0", "Text"), ("17:31:03  Android Auto: non installato; CarPlay: non installato", "Text"),
                            ("17:31:05  Online: Android Auto 1.0.0 (release)", "Good")]):
    d.text((42, by + 56 + i * 17), t, font=mono, fill=C[c])
im.save(sys.argv[1])
