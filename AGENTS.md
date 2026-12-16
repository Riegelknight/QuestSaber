# QuestSaber + MrSaber – Arbeitsanweisung für Agenten

Ein Spiel, zwei Plattformen (wie QuestFPV/PicoFPV):
- **QuestSaber** (Y:\Unity\QuestSaber, Unity 6000.6.5f1, Meta Quest 3) ist die Quelle. Nur hier wird am Spiel gearbeitet.
- **MrSaber** (Y:\Unity\MrSaber, Unity 2022.3.62f3, PICO 4) bekommt das Spiel per `python3 MrSaber/Tools/sync_from_quest.py`.
  PICO-eigen und vom Sync unberührt: `Assets/PicoPort` (PICO-Versionen von MetaSeeThrough/MetaHaptics/MetaPerformance,
  PicoPlatform, Build-Einstieg), `Assets/Scripts/PICO`, `Assets/Bloomfog` (URP-14-Renderpfad), Hauptszene, URP-Settings.
  Passt ein Sync-Patch nicht mehr, bricht das Skript ab und nennt ihn.
- Beide APKs tragen dieselbe Version (QuestSaber-apk13 / MrSaber-apk13).

## Build (Wächter)
- Der Nutzer startet einmal `Y:\Unity\WAECHTER.bat` (ein Wächter für QuestFPV, PicoFPV, QuestSaber, MrSaber; Builds nacheinander).
- Build anstoßen: `<Projekt>\_agent\build.request` mit Inhalt `push` (APK auch aufs Headset) oder `nopush`.
- Status: `_agent\build.status`, Ausgabe `_agent\build-output.txt`, Unity-Log `_buildlogs\build-*.log`.
- Vor jedem MrSaber-Build erst syncen. QuestSaber-Version vor einem neuen Stand in ProjectSettings hochzählen.
- Nie "Fix All"/"Apply All" in Meta XR Project Validation.

## Look (Beat Saber) – feste Regeln, der Build prüft sie (BuildAndroid.VerifyVrLook)
- Stage-Flächen haben keine eigene Farbe (kein _BaseColor in den Plattform-Shadern, Ambient schwarz): sichtbar
  nur über gespiegeltes Licht. Texturen (z. B. Linkin-Beton) zeigen sich nur, wo Licht hinfällt.
- Glow-Capture sieht NUR die Stage-Lichter (Layer 11), nie Säbel oder Noten (sonst färben sie die ganze Stage). Säbel beleuchten nur nahe Flächen als Linienlicht (SaberView.PublishLight -> SaberLight() in BloomFog.cginc), eingefahren = aus.
- Der Glow-Puffer kommt von einer RAUMFESTEN Capture-Kamera. Jeder Shader findet Glow und Spiegelung über
  `_BloomfogCaptureVP` / `_BloomfogCaptureV`, nie über das Auge (Bildschirmposition, UNITY_MATRIX_V).
  Sonst sitzen Glow/Spiegelung falsch und rutschen beim Kopf- oder Raumdrehen weg.
- Keine ArcViewer-Desktop-Teile übernehmen (Shader, Post-Processing): ArcViewer ist kein VR.
- Kein Stage-Objekt (Szene/Prefab) darf static sein: Static Batching friert es in Weltkoordinaten ein, dann
  dreht es sich nicht mit dem Raum (Plattform/Track blieb stehen).
- Kein Post-Processing auf der Hauptkamera (Bloom hat alles weiß überstrahlt), Hauptkamera LDR.
- URP HDR an (nur die Capture-Kamera nutzt es). Keine Reflection Probe: unter URP 17 sehen die CG-Shader
  sie nicht (nur die Standard-Spiegelung), die Spiegelungen kommen allein aus dem Glow-Puffer.
- Bloomfog-Pass: `requiresIntermediateTexture = true` und Quelle `activeColorTexture` (sonst bleibt der Glow
  bei HDR still schwarz). Standard-Spiegelung schwarz (sonst spiegelt alles den grauen Standardhimmel = "fast weiß").
- Look-Änderungen erst mit dem Bild-Check prüfen: `_agent\probe.request` (Umgebungsliste) ->
  Bilder in `Logs\VisualProbe\<Stage>\` (vorn, Boden, Raum 40° gedreht, Licht aus, Glow-Puffer).

## Regeln
- Nichts pushen oder committen ohne Zustimmung des Nutzers. Keine Screenshots.
