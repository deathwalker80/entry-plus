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
y0 = o + 14 + 6 * 54
d.rectangle((8, o + 14 + 54 - 4, 266, o + 14 + 54 + 52), fill=C["Panel"])
d.rounded_rectangle((26, o + 14 + 54 + 12, 50, o + 14 + 54 + 36), 6, fill=C["Field"]); d.text((38, o + 14 + 54 + 24), "2", font=bold, fill=C["Text"], anchor="mm")
d.text((62, o + 14 + 54 + 24), "Installa / aggiorna", font=body, fill=C["Text"], anchor="lm")
yy = o + 14 + 4 * 54
rr((12, yy, 260, yy + 48), 8, C["Hover"], C["Accent"]); d.rounded_rectangle((12, yy, 16, yy + 48), 3, fill=C["Accent"])
rr((26, yy + 12, 50, yy + 36), 6, C["Accent"]); d.text((38, yy + 24), "5", font=bold, fill=C["Text"], anchor="mm")
d.text((62, yy + 24), "Riavvio e rimozione", font=bold, fill=C["Text"], anchor="lm")
d.text((px, y), "Riavvio e rimozione", font=head, fill=C["Text"]); y += 32
y = wrap(px, y, pr - px, "Operazioni che cambiano lo stato della testata: ognuna chiede conferma.", body, C["Dim"]) + 14
cardB = by - 70
rr((px, y, pr, cardB), 10, C["Panel"], C["Border"])
cx = px + 16; cy = y + 14
cy = wrap(cx, cy, 880, "Riavvio: sync via SSH, poi reset 11 01 via diagnosi (porta 6801): il solo reboot via SSH ferma i servizi delle EntryNav2 ma non le riavvia. Se non risponde neanche la diagnosi: tasto di accensione dell'iDrive premuto per circa 30 secondi.", body, C["Dim"]) + 19
cy = wrap(cx, cy, 880, "Rimozione (INSTALLATION.md, \"Désinstaller\"): ferma prima Android Auto dal suo menu; / in scrittura solo per togliere /opt/aa e il plugin EntryAad, poi di nuovo in sola lettura. La cartella Plugins viene tolta solo se l'aveva creata Entry Plus ed e' vuota. CarPlay: servizio fermato (ridà l'iPhone alla testata), poi / in scrittura solo per togliere /opt/entry-carplay e il servizio; tolti anche i suoi dati. Alla fine serve un riavvio.", body, C["Dim"]) + 10
d.text((cx, cy + 4), "Cosa togliere:", font=bold, fill=C["Dim"]); x = cx + d.textlength("Cosa togliere:", font=bold) + 18
x = check(x, cy + 2, "Android Auto", True); check(x, cy + 2, "CarPlay", True); cy += 34
check(cx, cy, "Togli anche le impostazioni (/var/local/data/AA)", False)
x = px; yb = cardB + 14
for t, p in [("Riavvia la testata", True), ("Rimuovi", False)]:
    x = button(x, yb, t, p)
# log
rr((18, by + 8, W - 18, H + 32 - 14), 10, C["Panel"], C["Border"])
d.text((34, by + 22), "Registro completo", font=bold, fill=C["Dim"])
d.rectangle((34, by + 50, W - 34, H + 32 - 28), fill=C["Back"], outline=C["Border"])
for i, (t, c) in enumerate([("17:31:02  Collegato come root a 169.254.1.0", "Text"), ("17:31:03  Android Auto: non installato; CarPlay: non installato", "Text"),
                            ("17:31:05  Online: Android Auto 1.0.0 (release)", "Good")]):
    d.text((42, by + 56 + i * 17), t, font=mono, fill=C[c])
im.save(sys.argv[1])
