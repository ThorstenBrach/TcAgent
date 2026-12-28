/* Scans the stickers of the I/Os inside the page (TcAgent-internal#652). A code holds the mark of the plant and a fixed ID and no
   address: TCA:7K3FQ:S12. So the PC may get another address, and only a phone that is connected can do something with it. The browser reads the code itself where it can (Android),
   else jsQR (iPhone). The pictures of the camera stay on the phone. SPDX-License-Identifier: MIT */
"use strict";
const Scan = (() => {
  /** What a code says: {plant, id}; null when it is none of ours. */
  function read(text) { const m = /^TCA:([A-Z0-9]{4,8}):([SK][1-9]\d{0,5})$/.exec(text.trim()); return m && { plant: m[1], id: m[2] }; }
  let reader = null;
  /** -> async (picture, width, height) => text or null */
  async function makeReader() {
    if ("BarcodeDetector" in window) try { if ((await BarcodeDetector.getSupportedFormats()).includes("qr_code")) { const d = new BarcodeDetector({ formats: ["qr_code"] }); return async pic => (await d.detect(pic)).map(c => c.rawValue).find(t => t) || null; } } catch { }
    if (!window.jsQR) await new Promise((ok, no) => { const s = document.createElement("script"); s.src = "/jsqr.js"; s.onload = ok; s.onerror = () => no(new Error("jsqr.js")); document.head.append(s); });
    const c = document.createElement("canvas"), g = c.getContext("2d", { willReadFrequently: true });
    return async (pic, w, h) => { const k = Math.min(1, 800 / Math.max(w, h)); c.width = Math.round(w * k); c.height = Math.round(h * k); g.drawImage(pic, 0, 0, c.width, c.height); const r = jsQR(g.getImageData(0, 0, c.width, c.height).data, c.width, c.height); return r ? r.data : null; };
  }

  /** Opens the camera. found(code) answers a text when it is not the right one - the camera then goes on - or nothing. */
  async function open(found) {
    const d = document.createElement("dialog"), esc = Blocks.esc; d.id = "scan"; d.setAttribute("aria-labelledby", "scantitle");
    d.innerHTML = `<div class="bar"><h2 id="scantitle">${esc(L.scTitle)}</h2><button type="button" class="btn" id="scanlight" aria-pressed="false" hidden>${esc(L.scLight)}</button><button type="button" class="btn" id="scanclose">${esc(L.close)}</button></div><div id="scanview"><video playsinline muted></video><i aria-hidden="true"></i></div><p id="scansay" role="status">${esc(L.scAim)}</p><label class="btn" id="scanphoto">${esc(L.scPhoto)}<input type="file" accept="image/*" capture="environment" class="off"></label>`;
    document.body.append(d); const at = s => d.querySelector(s), video = at("video"), say = (t, bad) => { at("#scansay").textContent = t; at("#scansay").classList.toggle("x", !!bad); };
    let stream = null, over = false, last = "", lastAt = 0; const end = () => { over = true; if (stream) stream.getTracks().forEach(t => t.stop()); d.remove(); };
    d.onclose = end; at("#scanclose").onclick = () => d.close(); d.showModal();
    const take = async text => {
      if (over || text === last && Date.now() - lastAt < 3000) return; last = text; lastAt = Date.now();
      const code = read(text); if (!code) { say(L.scOther, true); return; }
      let why; try { why = await found(code); } catch (e) { why = e.message; }
      if (over) return; if (why) say(why, true); else { if (navigator.vibrate) navigator.vibrate(60); d.close(); }
    };
    at("input").onchange = async e => {
      const f = e.target.files[0]; e.target.value = ""; if (!f) return;
      try { reader ||= await makeReader(); const p = await createImageBitmap(f), text = await reader(p, p.width, p.height); last = ""; if (text) await take(text); else say(L.scNone, true); } catch (x) { say(x.message, true); }
    };
    try {
      if (!navigator.mediaDevices) throw new Error("no camera");
      reader ||= await makeReader(); const s = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: "environment" }, width: { ideal: 1280 }, height: { ideal: 720 } } });
      if (over) { s.getTracks().forEach(t => t.stop()); return; } stream = s; video.srcObject = s; await video.play();
    } catch (e) { if (!over) { at("#scanview").hidden = true; say(e.name === "NotAllowedError" ? L.scDenied : L.scNoCamera, true); } return; }
    // light, for a dark control cabinet
    const track = stream.getVideoTracks()[0], light = at("#scanlight");
    if (track.getCapabilities && track.getCapabilities().torch) { light.hidden = false; light.onclick = async () => { const on = light.getAttribute("aria-pressed") !== "true"; try { await track.applyConstraints({ advanced: [{ torch: on }] }); light.setAttribute("aria-pressed", on); } catch { light.hidden = true; } }; }
    while (!over) {
      if (video.videoWidth) try { const text = await reader(video, video.videoWidth, video.videoHeight); if (text) await take(text); } catch { }       // a frame that is not ready
      await new Promise(r => setTimeout(r, 150));
    }
  }
  return { open, read };
})();
if (typeof module !== "undefined") module.exports = Scan;
