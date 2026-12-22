window.qlVoice = (() => {
    let playId = 0;
    let currentAudio = null;

    function cleanText(raw) {
        if (!raw) return "";
        return String(raw)
            .replace(/[`*_#>]+/g, " ")
            .replace(/\[([^\]]+)\]\([^\)]+\)/g, "$1")
            .replace(/→/g, " sang ")
            .replace(/\s+/g, " ")
            .trim();
    }

    function chunkText(text, maxLen = 170) {
        const chunks = [];
        let rest = text;
        while (rest.length > maxLen) {
            let cut = -1;
            for (const sep of [". ", "! ", "? ", "; ", ", ", " "]) {
                const idx = rest.lastIndexOf(sep, maxLen);
                if (idx > 40) { cut = idx + sep.length; break; }
            }
            if (cut <= 0) cut = maxLen;
            chunks.push(rest.slice(0, cut).trim());
            rest = rest.slice(cut).trim();
        }
        if (rest) chunks.push(rest);
        return chunks;
    }

    function stop() {
        playId++;
        try {
            if (currentAudio) {
                currentAudio.pause();
                currentAudio.src = "";
                currentAudio = null;
            }
            if ("speechSynthesis" in window) window.speechSynthesis.cancel();
        } catch { }
    }

    function fallbackViSpeech(text, myId) {
        try {
            if (!("speechSynthesis" in window) || myId !== playId) return;
            const voices = window.speechSynthesis.getVoices() || [];
            const vi = voices.find(v => (v.lang || "").toLowerCase().startsWith("vi"));
            if (!vi) return;
            window.speechSynthesis.cancel();
            const u = new SpeechSynthesisUtterance(text);
            u.voice = vi;
            u.lang = vi.lang;
            u.rate = 1.05;
            window.speechSynthesis.speak(u);
        } catch { }
    }

    async function speak(raw) {
        const clean = cleanText(raw);
        if (!clean) return;
        stop();
        const myId = playId;
        const chunks = chunkText(clean);

        for (const chunk of chunks) {
            if (myId !== playId) return;
            const ok = await new Promise((resolve) => {
                try {
                    const audio = new Audio(`/api/tts?text=${encodeURIComponent(chunk)}`);
                    currentAudio = audio;
                    audio.onended = () => resolve(true);
                    audio.onerror = () => resolve(false);
                    const p = audio.play();
                    if (p && typeof p.catch === "function") p.catch(() => resolve(false));
                } catch {
                    resolve(false);
                }
            });
            if (!ok) {
                fallbackViSpeech(chunks.join(" "), myId);
                return;
            }
        }
    }

    function submitForm(id) {
        const el = document.getElementById(id);
        if (el && typeof el.submit === "function") el.submit();
    }

    return { speak, stop, submitForm };
})();
