"""Generates the diagrams of the docs (SVG, light and dark) in the TcAgent style.
Usage: pip install fonttools brotli, then: python tools/diagrams/build_diagrams.py tools/diagrams/fonts docs/img
Change texts here, not in the SVG files. The script reports texts that do not fit.
Fonts (SIL Open Font License 1.1): Exo 2 and Inter, embedded as small subsets so the pictures look the same everywhere."""
import base64, sys, pathlib
from xml.sax.saxutils import escape
from fontTools.ttLib import TTFont

FONTS, OUT = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
b64 = lambda n: base64.b64encode((FONTS / f"{n}.woff2").read_bytes()).decode()
FACE = "".join(f"@font-face{{font-family:'{f}';font-weight:{w};font-style:{s};src:url(data:font/woff2;base64,{b64(n)}) format('woff2')}}"
               for f, w, s, n in [("Exo 2", 700, "normal", "exo700"), ("Exo 2", 800, "italic", "exo800i"),
                                  ("Inter", 400, "normal", "inter400"), ("Inter", 600, "normal", "inter600")])
_f = {n: TTFont(FONTS / f"{n}.woff2") for n in ("exo700", "inter400", "inter600")}
_m = {n: (f.getBestCmap(), f["hmtx"], f["head"].unitsPerEm) for n, f in _f.items()}

THEMES = {
    "light": dict(bg="#FDFDFC", frame="#DADCDF", card="#F5F5F4", line="#DADCDF", red="#B80000", tint="#FBEAEA", tintline="#B80000",
                  ink="#16191D", soft="#474D55", grey="#6B7280", bar="#16191D", bartext="#F1F1F0", barsoft="#C3C8CE", onred="#FFFFFF", baracc="#F04A50"),
    "dark": dict(bg="#16191D", frame="#3A414B", card="#252A31", line="#3F4650", red="#F04A50", tint="#3B2126", tintline="#F04A50",
                 ink="#F1F1F0", soft="#C3C8CE", grey="#9AA1AB", bar="#F1F1F0", bartext="#16191D", barsoft="#474D55", onred="#16191D", baracc="#B80000"),
}
# class: font, size, colour token
CLS = {"title": ("exo700", 27, "ink"), "h": ("exo700", 17.5, "ink"), "hb": ("exo700", 17.5, "bartext"), "eb": ("inter600", 13, "red"),
       "s": ("inter400", 13.5, "soft"), "k": ("inter600", 13.5, "ink"), "r": ("inter600", 13.5, "red"), "i": ("inter400", 12.5, "grey"),
       "b": ("inter600", 13.5, "bartext"), "cp": ("inter600", 12.6, "bartext"), "bs": ("inter400", 13.5, "barsoft"), "n": ("inter600", 13, "onred"), "ba": ("inter600", 13.5, "baracc"),
       "m": ("mono", 12.5, "ink"), "mr": ("mono", 12.5, "red"), "ms": ("mono", 11.5, "ink"), "lp": ("inter600", 14.5, "ink")}
warnings = []

class Svg:
    def __init__(s, name, h, label, theme, eyebrow, title, w=1000):
        s.name, s.w, s.h, s.label, s.t, s.c, s.o = name, w, h, label, theme, THEMES[theme], []
        s.text(24, 42, eyebrow, "eb"); s.text(24, 74, title, "title")
    def width(s, t, cls):
        f, size, _ = CLS[cls]
        if f == "mono": return len(t) * size * 0.602
        cm, hm, u = _m[f]
        return sum(hm[cm[ord(ch)]][0] for ch in t) * size / u + (1.6 * len(t) if cls == "eb" else 0)
    def text(s, x, y, t, cls="s", a="start", maxw=None):
        if maxw and s.width(t, cls) > maxw: warnings.append(f"{s.name}: '{t}' {s.width(t, cls):.0f} > {maxw:.0f}")
        an = "" if a == "start" else f' text-anchor="{a}"'
        s.o.append(f'<text x="{x:g}" y="{y:g}" class="{cls}"{an}>{escape(t)}</text>')
    def lines(s, x, y, ls, cls="s", dy=19, maxw=None, a="start"):
        for l in ls:
            c, t = l if isinstance(l, tuple) else (cls, l)
            s.text(x, y, t, c, a, maxw); y += dy
        return y
    def rect(s, x, y, w, h, fill="card", line="line", rx=9, sw=1.3):
        st = f' stroke="{s.c[line]}" stroke-width="{sw}"' if line else ""
        s.o.append(f'<rect x="{x:g}" y="{y:g}" width="{w:g}" height="{h:g}" rx="{rx}" fill="{s.c[fill]}"{st}/>')
    def topcard(s, x, y, w, h, fill="card", top="red", b=6, r=10):
        s.k = getattr(s, "k", 0) + 1
        s.o.append(f'<clipPath id="k{s.k}"><rect x="{x:g}" y="{y:g}" width="{w:g}" height="{h:g}" rx="{r}"/></clipPath><g clip-path="url(#k{s.k})">'
                   f'<rect x="{x:g}" y="{y:g}" width="{w:g}" height="{h:g}" fill="{s.c[fill]}"/><rect x="{x:g}" y="{y:g}" width="{w:g}" height="{b}" fill="{s.c[top]}"/></g>')
    def leftcard(s, x, y, w, h, fill="card", b=5, r=8):
        s.o.append(f'<rect x="{x:g}" y="{y:g}" width="{2*r+b}" height="{h:g}" rx="{r}" fill="{s.c["red"]}"/>'
                   f'<path d="M{x+b:g},{y:g} h{w-b-r:g} q{r},0 {r},{r} v{h-2*r:g} q0,{r} -{r},{r} h-{w-b-r:g} z" fill="{s.c[fill]}"/>')
    def num(s, x, y, n, r=11):
        s.o.append(f'<circle cx="{x:g}" cy="{y:g}" r="{r}" fill="{s.c["red"]}"/>'); s.text(x, y + 4.7, str(n), "n", "middle")
    def tri(s, x, y, d="r", z=7, col="red"):
        p = {"r": f"M{x-z},{y-z} L{x},{y} L{x-z},{y+z} z", "l": f"M{x+z},{y-z} L{x},{y} L{x+z},{y+z} z", "u": f"M{x-z},{y+z} L{x},{y} L{x+z},{y+z} z"}[d]
        s.o.append(f'<path d="{p}" fill="{s.c[col]}"/>')
    def path(s, d, dash=False, sw=2.4, col="red"):
        s.o.append(f'<path d="{d}" fill="none" stroke="{s.c[col]}" stroke-width="{sw}" stroke-linejoin="round"' + (' stroke-dasharray="7 5"' if dash else "") + "/>")
    def arrow(s, x1, x2, y, dash=False):
        r = x2 > x1
        s.path(f"M{x1:g},{y:g} H{x2-6 if r else x2+6:g}", dash); s.tri(x2, y, "r" if r else "l")
    def save(s):
        s.o.append(f'<text x="{s.w-24}" y="{s.h-20}" class="w" text-anchor="end"><tspan fill="{s.c["red"]}">Tc</tspan><tspan fill="{s.c["ink"]}">Agent</tspan></text>')
        fam = {"exo700": "font-family:'Exo 2','Segoe UI',system-ui,sans-serif;font-weight:700", "inter400": "font-weight:400", "inter600": "font-weight:600",
               "mono": "font-family:Consolas,'DejaVu Sans Mono',monospace"}
        css = FACE + "text{font-family:Inter,'Segoe UI',system-ui,sans-serif;white-space:pre}.w{font-family:'Exo 2','Segoe UI',sans-serif;font-size:19px;font-weight:800;font-style:italic}"
        css += "".join(f".{k}{{{fam[f]};font-size:{z}px;fill:{s.c[c]}{';letter-spacing:1.6px' if k == 'eb' else ''}}}" for k, (f, z, c) in CLS.items())
        W, H = s.w, s.h
        head = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" width="{W}" height="{H}" role="img" aria-label="{escape(s.label, {chr(34): "&quot;"})}">\n<style>{css}</style>\n'
                f'<clipPath id="c"><rect width="{W}" height="{H}" rx="14"/></clipPath>\n<rect x=".75" y=".75" width="{W-1.5}" height="{H-1.5}" rx="13.5" fill="{s.c["bg"]}" stroke="{s.c["frame"]}" stroke-width="1.5"/>\n'
                f'<rect width="{W}" height="7" fill="{s.c["red"]}" clip-path="url(#c)"/>\n')
        (OUT / (s.name + ("-dark" if s.t == "dark" else "") + ".svg")).write_text(head + "\n".join(s.o) + "\n</svg>\n", encoding="utf-8", newline="\n")

def workflow(t):
    s = Svg("workflow-steps", 396, "The whole job in seven steps: understand, plan, implement, build, test, review, deploy. TcAgent enforces checkpoints at plan, build and deploy. Lessons, rules and skills stay for the next job.",
            t, "WORKFLOWS WITH CHECKPOINTS", "One job, from the idea to the running machine")
    steps = [("Understand", ["project, libraries,", "manuals"]), ("Plan", ["questions first,", "spec before", "code"]), ("Implement", ["code, I/O, HMI,", "by your rules"]),
             ("Build", ["check, fix,", "build"]), ("Test", ["TcUnit, Scope,", "simulation"]), ("Review", ["risks a compiler", "cannot see"]), ("Deploy", ["activate or", "online change,", "with proof"])]
    gates = {1: ["you confirm", "or skip"], 3: ["0 errors"], 6: ["allowed target,", "your confirmation"]}
    w, y, h = 121, 98, 138; g = (952 - 7 * w) / 6; X = lambda i: 24 + i * (w + g)
    for i, (n, d) in enumerate(steps):
        gate = i in gates; x = X(i)
        s.rect(x, y, w, h, "tint" if gate else "card", "red" if gate else "line", sw=2.2 if gate else 1.3)
        s.num(x + 22, y + 24, i + 1); s.text(x + 11, y + 62, n, "h", maxw=w - 16); s.lines(x + 11, y + 85, d, maxw=w - 13)
        if i < 6: s.tri(x + w + g / 2 + 4, y + h / 2, "r", 8)
        if gate:
            s.path(f"M{x+w/2:g},{y+h} V{y+h+20}", sw=2.6); s.rect(x, y + h + 20, w, 48, "bar", None)
            s.lines(x + w / 2, y + h + (40 if len(gates[i]) == 2 else 49), gates[i], "cp", 18, w - 8, "middle")
    s.lines(X(2) + w / 2, y + h + 40, ["Checkpoints", "TcAgent enforces"], "r", 18, a="middle")
    yb, xl, xr = 336, X(0) + w / 2, X(6) + w / 2
    s.path(f"M{xr:g},{y+h+70} V{yb-12} q0,12 -12,12 H{xl+12:g} q-12,0 -12,-12 V{y+h+12}", True); s.tri(xl, y + h + 4, "u", 8)
    tw = s.width("Lessons, rules and skills stay for the next job", "lp") + 32
    s.o.append(f'<rect x="{500-tw/2:g}" y="{yb-12}" width="{tw:g}" height="24" fill="{s.c["bg"]}"/>'); s.text(500, yb + 5, "Lessons, rules and skills stay for the next job", "lp", "middle")
    s.text(24, 376, "Check, build and test run the same way without an AI in your pipeline."); s.save()

def advisor(t):
    s = Svg("advisor-phases", 452, "The Advisor goes with the plant from development to operation: Advisor Shadow at night in the pipeline, Advisor Live at commissioning and in operation. It reads and advises, it changes nothing.",
            t, "THE ADVISOR", "It goes with the plant from development to operation")
    s.text(24, 99, "It reads and advises, it changes nothing.", "s")
    w, g = 296, 32
    data = [("Development", "Nightly in the pipeline", "Shadow", ["Who: the team", "Trigger: night, commit,", "failed pipeline"], ["In the morning: review and cause,", "each with an order"]),
            ("Commissioning", "Help at commissioning", "Live", ["Who: the commissioning engineer", "Trigger: the person in the chat", "Reads: values, chains, I/O"], ["At once: diagnosis in the", "conversation, with an order"]),
            ("Operation", "Troubleshooting in operation", "Live", ["Who: maintenance", "Trigger: person, PLC exception,", "your fault signals"], ["At once: cause and an order", "to fix it"])]
    for i, (p, h, m, a, b) in enumerate(data):
        x = 24 + i * (w + g)
        s.rect(x, 116, w, 42, "bar", None); s.num(x + 24, 137, i + 1); s.text(x + 46, 143, p, "hb")
        if i < 2: s.path(f"M{x+w+4},137 H{x+w+g-10}"); s.tri(x + w + g - 4, 137, "r", 8)
        s.topcard(x, 172, w, 212); s.text(x + 16, 204, h, "h", maxw=w - 24)
        lab = "Advisor " + m; pw = s.width(lab, "k") + 24
        if m == "Live": s.rect(x + 16, 216, pw, 26, "red", None, 13); s.text(x + 28, 234, lab, "n")
        else: s.rect(x + 16, 216, pw, 26, "bg", "red", 13); s.text(x + 28, 234, lab, "r")
        s.lines(x + 16, 268, a, maxw=w - 28); s.lines(x + 16, 335, b, "k", maxw=w - 28)
    s.lines(24, 411, ["You rate each finding; “Act on it” hands the order to an agent,", "which works with the usual workflows and checkpoints."]); s.save()

def knowledge(t):
    s = Svg("knowledge-files", 1086, "Where TcAgent keeps its knowledge: six levels from built-in to project, the same folder names on every level, and the files that are not layered",
            t, "KNOWLEDGE MANAGEMENT", "Every kind of knowledge, on every level")
    s.rect(24, 94, 952, 72, "bar", None); s.text(40, 118, "Agent guide (skill) – how the agent works with TcAgent", "hb")
    s.lines(40, 138, ["The same for every project. Installed as a skill (SKILL.md) for Claude Code, Copilot CLI, Gemini CLI and Codex by Set up clients;", "optional in the project: AGENTS.md, CLAUDE.md, GEMINI.md, copilot-instructions.md"], "bs", 18, 930)
    s.text(24, 197, "Read in this order, the later level wins", "r"); s.arrow(24 + s.width("Read in this order, the later level wins", "r") + 14, 976, 192.5)
    L = [("Built-in", ["knowledge\\"], ["shipped with", "TcAgent.exe"], ["newer versions", "when you accept"]),
         ("Company", ["TCAGENT_COMPANY"], ["network share or", "Git repository"], ["changes by", "pull request"]),
         ("You", ["%LOCALAPPDATA%", "\\TcAgent\\"], ["your personal style"], ["every solution"]),
         ("Team", ["TCAGENT_TEAM"], ["shared folder or", "Git, several: ;"], ["everybody in", "the team"]),
         ("Platform", ["platforms\\<name>\\"], ["of company or you;", "own repos"], ["detected from", "the libraries"]),
         ("Project", ["<solution>", "\\.tcagent\\"], ["in Git with", "the project"], ["this solution"])]
    w, g = 150, 10.4
    for i, (n, m, a, b) in enumerate(L):
        x = 24 + i * (w + g); last = i == 5
        s.rect(x, 208, w, 148, "tint" if last else "card", "red" if last else "line", sw=2.2 if last else 1.3)
        s.num(x + 22, 229, i + 1); s.text(x + 41, 235, n, "h")
        y = s.lines(x + 11, 260, m, "m", 17, w - 14); y = s.lines(x + 11, y + 2, a, "s", 17, w - 14); s.lines(x + 11, y + 2, b, "i", 16, w - 14)
    s.lines(24, 380, ["A file with the same name replaces the earlier one; lessons, references and manual templates are collected from all levels. A file marked",
                      "tcagent-locked cannot be replaced; disabled.json switches a file off without changing it. All of it in the Knowledge window, tab Files."], "i", 18, 952)
    C = (24, 300, 534, 760)
    for x, n in zip(C, ["What", "Same folder on every level", "Read and written with", "Good to know"]): s.text(x + (0 if x == 24 else 0), 432, n, "r")
    R = [("Coding rules", "what your code must look like", "coding-rules\\<topic>.md", ["tc_coding_rules", "tc_coding_rules_add"], ["all files apply, one topic per file"]),
         ("Risk rules", "what the risk analysis checks", "risk-rules\\<topic>.md", ["tc_risk_rules", "tc_doc risks"], ["a gate in the pipeline: --fail-on"]),
         ("Skills", "how you do a kind of task", "skills\\<name>\\SKILL.md", ["tc_skills"], ["Agent Skills format,", "mirrored to the CLIs"]),
         ("Workflows", "steps with checkpoints", "workflows\\<name>\\WORKFLOW.md", ["tc_workflow", "tc_improve"], ["spec-ok, check-ok,", "build-ok (0 errors), tests-ok"]),
         ("Prompts", "prepared requests, chosen with /", "prompts\\<name>.md", ["TcAgent Chat · prompts"], ["for people; values asked", "in a card"]),
         ("Lessons learned", "hard-won solutions, recalled on errors", "lessons\\<topic>.md", ["tc_lessons"], ["promoted upwards after", "a name check"]),
         ("Reference", "manuals, data sheets, URLs", "knowledge.md · knowledge\\", ["tc_docs", "tc_docs_add"], ["Beckhoff InfoSys is built in"]),
         ("Manual templates", "your style for user manuals", "doc-templates\\", ["tc_userdoc"], [])]
    for i, (n, d, f, tl, gd) in enumerate(R):
        y = 444 + i * 56; s.leftcard(24, y, 952, 49)
        s.text(42, y + 21, n, "h"); s.text(42, y + 39, d, "i", maxw=250); s.text(C[1], y + 29, f, "m", maxw=230)
        for ls, x, c in ((tl, C[2], "mr"), (gd, C[3], "s")): s.lines(x, y + (29 if len(ls) == 1 else 20), ls, c, 18, 212)
    s.text(24, 922, "Not layered", "r"); s.text(108, 922, "kept in one place", "s")
    N = [("Program memory", ["<solution>\\.tcagent\\", "doc-summaries.json"], ["tc_doc – explanations", "of your program"]), ("Run logs", ["%LOCALAPPDATA%\\", "TcAgent\\runs\\"], ["tc_improve – how the", "workflows develop"]),
         ("Sources lock", ["<level>\\", "skills.lock.json"], ["tc_sources – installed", "items at a commit"]), ("Feedback", ["feedback\\ or", "TCAGENT_FEEDBACK"], ["tc_feedback – shared", "as a GitHub issue"])]
    for i, (n, m, d) in enumerate(N):
        x = 24 + i * 241; s.rect(x, 934, 229, 104); s.text(x + 13, 957, n, "h"); s.lines(x + 13, 977, m, "m", 16, 210); s.lines(x + 13, 1011, d, "i", 16, 210)
    s.lines(24, 1059, ["Plain Markdown / JSON with front matter – editable by hand. Project files belong in Git;", "company and team levels can be Git repositories as well."], "i", 16); s.save()

def architecture(t):
    s = Svg("architecture", 572, "Architecture: AI clients talk MCP to TcAgent; TcAgent drives Visual Studio via COM, the TcAgentBridge extension via a named pipe and the runtime via ADS, and reads the knowledge levels",
            t, "HOW IT WORKS", "One server between your AI client and TwinCAT")
    lx, lw, cx, cw, rx, rw = 24, 262, 372, 262, 730, 246
    s.rect(lx, 98, lw, 200); s.text(lx + 16, 127, "AI clients and pipeline", "h")
    s.lines(lx + 16, 152, ["Claude Desktop / Claude Code", "GitHub Copilot (VS, CLI)", "Gemini CLI", "ChatGPT / Codex CLI", "TcAgent Chat + Ctrl+Shift+Q", "CI pipeline (command line)"], dy=23, maxw=lw - 26)
    s.rect(lx, 316, lw, 204); s.text(lx + 16, 345, "Knowledge levels & memory", "h")
    s.lines(lx + 16, 370, ["built-in · company · you · team ·", "platform · project (later wins)", "rules, skills, workflows,", "prompts, lessons", "InfoSys, URLs, docs;", "Git or shares"], dy=23, maxw=lw - 26)
    s.o.append(f'<rect x="{cx}" y="98" width="{cw}" height="422" rx="12" fill="{s.c["tint"]}" stroke="{s.c["red"]}" stroke-width="2.4"/>')
    s.o.append(f'<path d="M{cx},158 V110 q0,-12 12,-12 h{cw-24} q12,0 12,12 V158 z" fill="{s.c["red"]}"/>')
    s.o.append(f'<text x="{cx+18}" y="125" class="h" style="fill:{s.c["onred"]};font-size:21px">TcAgent</text>'); s.text(cx + 18, 146, "MCP server, .NET 8", "n")
    y = 188
    for h, d in [("100+ tools", ["code, check/build, navigation,", "library APIs, I/O, tasks, runtime, docs"]), ("Guardrails", ["allowed targets, modes,", "audit log, dry-run diffs"]), ("Workflows and skills", ["with checkpoints,", "from Git with tc_sources"]),
                 ("Self-improvement", ["run logs, tc_improve"]), ("Feedback loop", ["tc_feedback"])]:
        s.text(cx + 18, y, h, "k"); y = s.lines(cx + 18, y + 19, d, dy=19, maxw=cw - 26) + 14
    V = [(98, 118, "Visual Studio 2022 / XAE Shell", ["Automation Interface + DTE, the", "instance you use: code, build,", "activate, start/stop, TcUnit"], "COM"),
         (234, 146, "TcAgentBridge (VS ext.)", ["cursor, selection, go to def.", "references, compiled-lib APIs", "chat window, inline ask", "Knowledge, TcUnit, Changes"], "named pipe"),
         (398, 122, "TwinCAT runtime", ["local or allowed AmsNetIds", "read and write variables,", "states, Config mode"], "ADS")]
    for y, h, n, d, l in V:
        s.topcard(rx, y, rw, h); fs = "h"
        s.o.append(f'<text x="{rx+14}" y="{y+32}" class="h" style="font-size:{15.4 if len(n) > 26 else 17.5}px">{escape(n)}</text>'); s.lines(rx + 14, y + 57, d, dy=21, maxw=rw - 20)
        ym = y + h / 2; s.arrow(cx + cw + 3, rx - 3, ym); s.text((cx + cw + rx) / 2 - 2, ym - 11, l, "ms", "middle")
    s.arrow(lx + lw + 3, cx - 4, 198); s.text((lx + lw + cx) / 2, 187, "MCP", "ms", "middle"); s.text((lx + lw + cx) / 2, 216, "(stdio)", "ms", "middle")
    s.arrow(cx - 4, lx + lw + 3, 418); s.save()

def runner(t):
    s = Svg("runner-flow", 836, "How a TwinCAT pipeline runs: git push to GitHub, the self-hosted runner on the build machine fetches the job, runs TcAgent steps with a hidden Visual Studio and TwinCAT XAE, and sends the results back to GitHub",
            t, "IN YOUR PIPELINE", "From git push to the results, on your own build machine")
    lanes = [(24, 196, "DEVELOPER PC"), (282, 238, "GITHUB"), (602, 374, "BUILD MACHINE")]
    for x, w, n in lanes: s.o.append(f'<rect x="{x}" y="98" width="{w}" height="542" rx="12" fill="none" stroke="{s.c["line"]}" stroke-width="1.6"/>'); s.text(x + 14, 124, n, "eb")
    s.text(748, 124, "your PC, a VM or a Beckhoff IPC", "i", maxw=222)
    s.rect(36, 138, 172, 112, "tint", "red", sw=2); s.text(48, 163, "TwinCAT project", "h"); s.lines(48, 185, ["Visual Studio / XAE,", "agent with TcAgent", ("m", "git commit")], dy=20, maxw=155)
    s.lines(36, 280, ["Only pushes - it does", "not have to be switched", "on while the pipeline", "runs."], dy=19, maxw=172)
    gx, gw = 294, 214
    s.rect(gx, 138, gw, 124); s.text(gx + 12, 163, "Repository (private)", "h"); s.lines(gx + 12, 186, [".github/workflows/", "  twincat.yml", ".tcagent/pipeline.json", "TwinCAT/*.sln …"], "m", 19, gw - 16)
    s.rect(gx, 276, gw, 112); s.text(gx + 12, 301, "Actions", "h"); s.lines(gx + 12, 323, ["the job waits for a runner", ("m", "runs-on: [self-hosted,"), ("m", "  windows, twincat]")], dy=20, maxw=gw - 16)
    s.rect(gx, 402, gw, 226, "tint", "red", sw=2); s.text(gx + 12, 427, "Results of the run", "h")
    s.lines(gx + 12, 452, ["✓ / ✗ per step with log", "summary table", "compiler errors as", "annotations on the code", "artifact twincat-results:", "JUnit, HTML doc + risks"], dy=23, maxw=gw - 16)
    bx, bw = 614, 350
    s.rect(bx, 138, bw, 154, "tint", "red", sw=2); s.text(bx + 12, 163, "GitHub runner", "h"); s.text(bx + 140, 163, "C:\\actions-runner", "m")
    s.lines(bx + 12, 185, ["runs as the logged-on user (desktop session),", "no service; started at logon by a scheduled", "task (setup-runner.ps1)"], dy=19, maxw=bw - 16)
    s.text(bx + 12, 250, ".env:"); s.lines(bx + 50, 250, ["TCAGENT=C:\\Tools\\TcAgent\\TcAgent.exe", "TCAGENT_ALLOW_TARGETS=local"], "m", 19, bw - 54)
    s.rect(bx, 306, bw, 66); s.text(bx + 12, 331, "Fresh checkout of the pushed commit", "h", maxw=bw - 16); s.text(bx + 12, 354, "C:\\actions-runner\\_work\\<repo>\\<repo>", "m", maxw=bw - 16)
    s.rect(bx, 386, bw, 242); s.num(bx + 22, 410, 4); s.text(bx + 42, 416, "TcAgent.exe ci", "h"); s.text(bx + 170, 416, "steps from pipeline.json", "s", maxw=172)
    for i, (c, d) in enumerate([("doctor", "machine ready?"), ("check", "check all objects"), ("build", "build the solution"), ("doc --risks", "documentation + risk list")]):
        y = 434 + i * 36; s.rect(bx + 12, y, 142, 28, "bg", "line", 6); s.text(bx + 22, y + 18.5, f"{i+1}  {c}", "m"); s.text(bx + 164, y + 18.5, d, maxw=180)
    s.rect(bx + 12, 584, bw - 24, 32, "bar", None, 7); s.text(bx + 22, 604.5, "check, build, doc: each its own hidden IDE", "b", maxw=bw - 40)
    s.num(251, 168, 1); s.arrow(211, 291, 190); s.text(251, 211, "push", "r", "middle")
    s.num(561, 168, 2); s.arrow(611, 511, 190, True); s.lines(561, 211, ["asks", "for jobs"], "r", 17, a="middle")
    s.num(561, 300, 3); s.arrow(511, 611, 322); s.lines(561, 343, ["job +", "checkout"], "r", 17, a="middle")
    s.num(561, 478, 5); s.arrow(611, 511, 500); s.lines(561, 521, ["exit codes,", "logs, files"], "r", 17, 82, "middle")
    for i, l in enumerate(["You push. GitHub starts the workflow; the job waits until a runner with matching labels is free.",
                           "The runner asks GitHub for work - outgoing HTTPS only, no open port and no inbound connection to your machine.",
                           "It takes the job and checks out exactly the pushed commit - local, unpushed changes are not part of the build.",
                           "TcAgent.exe ci runs the steps one after the other; one TwinCAT runtime per machine, so one job at a time.",
                           "Exit code per step: 0 OK · 1 project error (red) · 2 refused (configuration) · 3 build machine problem."]):
        y = 668 + i * 31; s.num(37, y, i + 1); s.text(58, y + 4.8, l, maxw=900 if i < 4 else 830)
    s.save()

for t in THEMES:
    for f in (workflow, advisor, knowledge, architecture, runner): f(t)
print("\n".join(sorted(set(warnings))) or "all texts fit")
