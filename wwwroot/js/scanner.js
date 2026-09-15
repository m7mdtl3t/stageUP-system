(() => {
    "use strict";

    const app = document.getElementById("scannerApp");
    if (!app) return;

    const eventId = Number(app.dataset.eventId || 0);
    const checkInUrl = app.dataset.checkInUrl;
    const statsUrl = app.dataset.statsUrl;
    const csrfToken = document.querySelector('#antiforgeryForm input[name="__RequestVerificationToken"]')?.value;
    const startButton = document.getElementById("startScanner");
    const stopButton = document.getElementById("stopScanner");
    const torchButton = document.getElementById("torchButton");
    const placeholder = document.getElementById("cameraPlaceholder");
    const overlay = document.getElementById("resultOverlay");
    const closeResultButton = document.getElementById("closeResult");
    const connectionBadge = document.getElementById("connectionBadge");
    const attendedCount = document.getElementById("attendedCount");
    const manualForm = document.getElementById("manualForm");
    const manualCode = document.getElementById("manualCode");
    const eventSelect = document.getElementById("eventSelect");
    const toast = document.getElementById("toast");

    let scanner = null;
    let scannerRunning = false;
    let scanLocked = false;
    let torchOn = false;
    let audioContext = null;
    let statsTimer = null;

    function setConnectionState() {
        if (!connectionBadge) return;
        const online = navigator.onLine;
        connectionBadge.classList.toggle("online", online);
        connectionBadge.classList.toggle("offline", !online);
        connectionBadge.lastChild.textContent = online ? " متصل" : " غير متصل";
    }

    function showToast(message) {
        if (!toast) return;
        toast.textContent = message;
        toast.hidden = false;
        window.setTimeout(() => { toast.hidden = true; }, 3500);
    }

    function ensureAudio() {
        const AudioContextClass = window.AudioContext || window.webkitAudioContext;
        if (!AudioContextClass) return;
        audioContext ??= new AudioContextClass();
        if (audioContext.state === "suspended") audioContext.resume();
    }

    function tone(frequency, start, duration, type = "sine", gainValue = 0.16) {
        if (!audioContext) return;
        const oscillator = audioContext.createOscillator();
        const gain = audioContext.createGain();
        oscillator.type = type;
        oscillator.frequency.value = frequency;
        gain.gain.setValueAtTime(gainValue, audioContext.currentTime + start);
        gain.gain.exponentialRampToValueAtTime(0.001, audioContext.currentTime + start + duration);
        oscillator.connect(gain);
        gain.connect(audioContext.destination);
        oscillator.start(audioContext.currentTime + start);
        oscillator.stop(audioContext.currentTime + start + duration);
    }

    function playSuccess() {
        ensureAudio();
        tone(660, 0, 0.13);
        tone(880, 0.14, 0.22);
        navigator.vibrate?.(120);
    }

    function playError() {
        ensureAudio();
        tone(190, 0, 0.22, "square", 0.12);
        tone(150, 0.25, 0.28, "square", 0.12);
        navigator.vibrate?.([180, 80, 260]);
    }

    function formatTime(value) {
        if (!value) return "";
        const text = String(value).trim();
        const hasTimeZone = /(?:Z|[+-]\d{2}:?\d{2})$/i.test(text);
        const date = new Date(hasTimeZone ? text : `${text}Z`);
        if (Number.isNaN(date.getTime())) return "";
        return new Intl.DateTimeFormat("ar-EG", {
            hour: "numeric",
            minute: "2-digit",
            timeZone: "Africa/Cairo"
        }).format(date);
    }

    function showResult(result) {
        const isSuccess = result.status === "success";
        const errorTitles = {
            already_used: "التذكرة مستخدمة من قبل",
            phone_already_used: "رقم الموبايل دخل قبل كده",
            wrong_event: "تذكرة فعالية أخرى",
            inactive: "تسجيل الدخول متوقف",
            offline: "لا يوجد اتصال",
            invalid: "التذكرة غير صالحة"
        };
        overlay.className = `result-overlay ${isSuccess ? "success" : "error"}`;
        document.getElementById("resultIcon").textContent = isSuccess ? "✓" : "!";
        document.getElementById("resultTitle").textContent = isSuccess
            ? "تم الدخول بنجاح"
            : errorTitles[result.status] || "تعذر تسجيل الدخول";
        document.getElementById("guestName").textContent = result.guestName || "";
        document.getElementById("seniorName").textContent = result.seniorName
            ? `ضيف لدى: ${result.seniorName}`
            : "";
        document.getElementById("resultMessage").textContent = result.message || "";
        const time = formatTime(result.attendanceTime);
        document.getElementById("attendanceTime").textContent = time ? `وقت التسجيل: ${time}` : "";
        overlay.hidden = false;

        if (Number.isInteger(result.attendedCount) && attendedCount)
            attendedCount.textContent = result.attendedCount;

        if (isSuccess) playSuccess(); else playError();

    }

    function closeResult() {
        overlay.hidden = true;
        scanLocked = false;
        try { scanner?.resume(); } catch { /* Scanner may already be running. */ }
    }

    async function submitCode(code) {
        if (scanLocked || !code) return;
        scanLocked = true;
        try { scanner?.pause(true); } catch { /* Manual entry or unsupported pause. */ }

        if (!navigator.onLine) {
            showResult({ status: "offline", message: "الاتصال بالسيرفر مقطوع. حاول مرة أخرى بعد رجوع الإنترنت." });
            return;
        }

        try {
            const controller = new AbortController();
            const timeout = window.setTimeout(() => controller.abort(), 6000);
            const response = await fetch(checkInUrl, {
                method: "POST",
                credentials: "same-origin",
                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": csrfToken
                },
                body: JSON.stringify({ code, eventId }),
                signal: controller.signal
            });
            window.clearTimeout(timeout);

            if (response.status === 401 || response.redirected) {
                window.location.href = `/Account/Login?returnUrl=${encodeURIComponent(window.location.pathname + window.location.search)}`;
                return;
            }
            if (!response.ok) throw new Error(`Server returned ${response.status}`);
            showResult(await response.json());
        } catch (error) {
            showResult({
                status: "offline",
                message: "تعذر الاتصال بالسيرفر. تأكد من الإنترنت ثم حاول مرة أخرى."
            });
        }
    }

    async function startScanner() {
        if (!eventId || scannerRunning) return;
        ensureAudio();
        if (typeof Html5Qrcode === "undefined") {
            showToast("تعذر تحميل مشغل الكاميرا.");
            return;
        }

        scanner ??= new Html5Qrcode("reader", { verbose: false });
        try {
            await scanner.start(
                { facingMode: "environment" },
                {
                    fps: 10,
                    qrbox: (width, height) => {
                        const size = Math.floor(Math.min(width, height) * 0.72);
                        return { width: size, height: size };
                    },
                    aspectRatio: 1
                },
                decodedText => submitCode(decodedText),
                () => { }
            );
            scannerRunning = true;
            placeholder?.classList.add("hidden");
            startButton.hidden = true;
            stopButton.hidden = false;
            torchButton.hidden = false;
        } catch (error) {
            showToast("لم نتمكن من تشغيل الكاميرا. اسمح للموقع باستخدام الكاميرا وحاول مرة أخرى.");
        }
    }

    async function stopScanner() {
        if (!scanner || !scannerRunning) return;
        try { await scanner.stop(); } catch { /* Camera may already be stopped. */ }
        scannerRunning = false;
        torchOn = false;
        placeholder?.classList.remove("hidden");
        startButton.hidden = false;
        stopButton.hidden = true;
        torchButton.hidden = true;
        torchButton.textContent = "تشغيل الفلاش";
    }

    async function toggleTorch() {
        if (!scannerRunning) return;
        try {
            torchOn = !torchOn;
            await scanner.applyVideoConstraints({ advanced: [{ torch: torchOn }] });
            torchButton.textContent = torchOn ? "إيقاف الفلاش" : "تشغيل الفلاش";
        } catch {
            torchOn = false;
            torchButton.hidden = true;
            showToast("الفلاش غير متاح على هذا الجهاز.");
        }
    }

    async function refreshStats() {
        if (!eventId || !navigator.onLine || document.hidden) return;
        try {
            const response = await fetch(`${statsUrl}?eventId=${eventId}`, {
                credentials: "same-origin",
                cache: "no-store"
            });
            if (!response.ok) return;
            const stats = await response.json();
            attendedCount.textContent = stats.attended;
        } catch { /* The connection badge communicates the network state. */ }
    }

    startButton?.addEventListener("click", startScanner);
    stopButton?.addEventListener("click", stopScanner);
    torchButton?.addEventListener("click", toggleTorch);
    closeResultButton?.addEventListener("click", closeResult);
    manualForm?.addEventListener("submit", event => {
        event.preventDefault();
        const value = manualCode.value.trim();
        manualCode.value = "";
        submitCode(value);
    });
    eventSelect?.addEventListener("change", () => {
        window.location.href = `/Scanner?eventId=${encodeURIComponent(eventSelect.value)}`;
    });
    window.addEventListener("online", () => { setConnectionState(); refreshStats(); });
    window.addEventListener("offline", setConnectionState);
    document.addEventListener("visibilitychange", () => { if (!document.hidden) refreshStats(); });

    setConnectionState();
    refreshStats();
    statsTimer = window.setInterval(refreshStats, 15000);
    window.addEventListener("beforeunload", () => {
        if (statsTimer) window.clearInterval(statsTimer);
        if (scannerRunning) scanner.stop().catch(() => { });
    });
})();
