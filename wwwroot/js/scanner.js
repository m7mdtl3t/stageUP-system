(() => {
    "use strict";

    const app = document.getElementById("scannerApp");
    if (!app) return;

    const eventId = Number(app.dataset.eventId || 0);
    const checkInUrl = app.dataset.checkInUrl;
    const searchUrl = app.dataset.searchUrl;
    const seniorSearchUrl = app.dataset.seniorSearchUrl;
    const manualCheckInUrl = app.dataset.manualCheckInUrl;
    const recentActivityUrl = app.dataset.recentActivityUrl;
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
    const eventSelect = document.getElementById("eventSelect");
    const toast = document.getElementById("toast");
    const openGuestSearchButton = document.getElementById("openGuestSearch");
    const guestSearchOverlay = document.getElementById("guestSearchOverlay");
    const closeGuestSearchButton = document.getElementById("closeGuestSearch");
    const guestSearchInput = document.getElementById("guestSearchInput");
    const seniorSearchInput = document.getElementById("seniorSearchInput");
    const guestSearchStatus = document.getElementById("guestSearchStatus");
    const guestSearchResults = document.getElementById("guestSearchResults");
    const recentScansList = document.getElementById("recentScansList");
    const recentLimitButtons = document.querySelectorAll(".recent-scans-limit button");

    let scanner = null;
    let scannerRunning = false;
    let scanLocked = false;
    let torchOn = false;
    let audioContext = null;
    let statsTimer = null;
    let searchTimer = null;
    let searchRequest = null;
    let recentTake = 10;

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
        refreshRecentActivity();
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

    function openGuestSearch() {
        if (!guestSearchOverlay) return;
        scanLocked = true;
        try { scanner?.pause(true); } catch { /* Camera may not be running yet. */ }
        guestSearchOverlay.hidden = false;
        window.setTimeout(() => guestSearchInput?.focus(), 50);
    }

    function closeGuestSearch(resumeCamera = true) {
        if (!guestSearchOverlay) return;
        guestSearchOverlay.hidden = true;
        if (guestSearchInput) guestSearchInput.value = "";
        if (seniorSearchInput) seniorSearchInput.value = "";
        if (guestSearchResults) guestSearchResults.replaceChildren();
        if (guestSearchStatus) guestSearchStatus.textContent = "اكتب حرفين على الأقل في إحدى الخانتين.";
        searchRequest?.abort();
        if (searchTimer) window.clearTimeout(searchTimer);
        if (resumeCamera) {
            scanLocked = false;
            try { scanner?.resume(); } catch { /* Camera may not be running yet. */ }
        }
    }

    function appendText(parent, tagName, className, text) {
        const element = document.createElement(tagName);
        element.className = className;
        element.textContent = text;
        parent.appendChild(element);
        return element;
    }

    function renderGuestSearchResults(results) {
        guestSearchResults.replaceChildren();
        if (!results.length) {
            guestSearchStatus.textContent = "مفيش جيست مطابق للبحث في الفعالية الحالية.";
            return;
        }

        guestSearchStatus.textContent = `ظهر ${results.length} نتيجة`;
        results.forEach(guest => {
            const card = document.createElement("article");
            card.className = "guest-search-result";

            const details = document.createElement("div");
            details.className = "guest-search-result-details";
            appendText(details, "strong", "guest-search-result-name", guest.guestName);
            appendText(details, "span", "guest-search-result-meta", `السينيور: ${guest.seniorName}`);
            if (guest.phoneLast4)
                appendText(details, "span", "guest-search-result-meta", `رقم الموبايل ينتهي بـ ${guest.phoneLast4}`);
            card.appendChild(details);

            if (guest.isAttended) {
                const time = formatTime(guest.attendanceTime);
                appendText(card, "span", "guest-search-result-state used", time ? `دخل الساعة ${time}` : "دخل من قبل");
            } else if (guest.phoneAlreadyUsed) {
                const time = formatTime(guest.previousAttendanceTime);
                const state = appendText(card, "span", "guest-search-result-state blocked", "الرقم دخل من قبل");
                state.title = `${guest.previousGuestName || ""} - ${guest.previousSeniorName || ""}${time ? ` - ${time}` : ""}`;
                appendText(details, "span", "guest-search-result-warning", `دخل باسم ${guest.previousGuestName} عند ${guest.previousSeniorName}${time ? ` الساعة ${time}` : ""}`);
            } else {
                const button = appendText(card, "button", "guest-search-checkin", "تسجيل الدخول");
                button.type = "button";
                button.addEventListener("click", () => manualGuestCheckIn(guest.guestId, button));
            }

            guestSearchResults.appendChild(card);
        });
    }

    function renderSeniorSearchResults(results) {
        guestSearchResults.replaceChildren();
        if (!results.length) {
            guestSearchStatus.textContent = "مفيش سينيور مطابق للبحث في الفعالية الحالية.";
            return;
        }

        guestSearchStatus.textContent = `ظهر ${results.length} سينيور`;
        results.forEach(senior => {
            const card = document.createElement("article");
            card.className = "guest-search-result senior-search-result";

            const details = document.createElement("div");
            details.className = "guest-search-result-details";
            appendText(details, "strong", "guest-search-result-name", senior.seniorName);
            if (senior.phoneLast4)
                appendText(details, "span", "guest-search-result-meta", `رقم الموبايل ينتهي بـ ${senior.phoneLast4}`);
            appendText(details, "span", "guest-search-result-meta", `${senior.guestsCount} جيست`);
            card.appendChild(details);

            const button = appendText(card, "button", "senior-search-open", "عرض الجيستات");
            button.type = "button";
            button.addEventListener("click", () => loadSeniorGuests(senior, button));
            guestSearchResults.appendChild(card);
        });
    }

    async function loadSeniorGuests(senior, button) {
        button.disabled = true;
        button.textContent = "جاري التحميل...";
        guestSearchStatus.textContent = `جاري تحميل جيستات ${senior.seniorName}...`;
        try {
            const response = await fetch(`${searchUrl}?eventId=${eventId}&seniorId=${senior.seniorId}`, {
                credentials: "same-origin",
                cache: "no-store"
            });
            if (!response.ok) throw new Error(`Server returned ${response.status}`);
            const results = await response.json();
            renderGuestSearchResults(results);
            guestSearchStatus.textContent = results.length
                ? `جيستات السينيور: ${senior.seniorName}`
                : `السينيور ${senior.seniorName} ملوش جيستات.`;
        } catch {
            guestSearchStatus.textContent = "تعذر تحميل جيستات السينيور. حاول مرة أخرى.";
            button.disabled = false;
            button.textContent = "عرض الجيستات";
        }
    }

    async function searchEntries(input, searchBy) {
        const term = input?.value.trim() || "";
        guestSearchResults?.replaceChildren();
        searchRequest?.abort();
        if (term.length < 2) {
            guestSearchStatus.textContent = "اكتب حرفين على الأقل للبحث.";
            return;
        }

        guestSearchStatus.textContent = "جاري البحث...";
        searchRequest = new AbortController();
        try {
            const endpoint = searchBy === "senior" ? seniorSearchUrl : searchUrl;
            const response = await fetch(`${endpoint}?eventId=${eventId}&query=${encodeURIComponent(term)}`, {
                credentials: "same-origin",
                cache: "no-store",
                signal: searchRequest.signal
            });
            if (response.status === 401 || response.redirected) {
                window.location.href = `/Account/Login?returnUrl=${encodeURIComponent(window.location.pathname + window.location.search)}`;
                return;
            }
            if (!response.ok) throw new Error(`Server returned ${response.status}`);
            const results = await response.json();
            if (searchBy === "senior") renderSeniorSearchResults(results);
            else renderGuestSearchResults(results);
        } catch (error) {
            if (error.name !== "AbortError")
                guestSearchStatus.textContent = "تعذر البحث. تأكد من الإنترنت وحاول مرة أخرى.";
        }
    }

    async function manualGuestCheckIn(guestId, button) {
        if (!navigator.onLine) {
            closeGuestSearch(false);
            showResult({ status: "offline", message: "الاتصال بالسيرفر مقطوع. حاول مرة أخرى بعد رجوع الإنترنت." });
            return;
        }

        button.disabled = true;
        button.textContent = "جاري التسجيل...";
        try {
            const response = await fetch(manualCheckInUrl, {
                method: "POST",
                credentials: "same-origin",
                headers: {
                    "Content-Type": "application/json",
                    "RequestVerificationToken": csrfToken
                },
                body: JSON.stringify({ guestId, eventId })
            });
            if (response.status === 401 || response.redirected) {
                window.location.href = `/Account/Login?returnUrl=${encodeURIComponent(window.location.pathname + window.location.search)}`;
                return;
            }
            if (!response.ok) throw new Error(`Server returned ${response.status}`);
            const result = await response.json();
            closeGuestSearch(false);
            showResult(result);
        } catch {
            closeGuestSearch(false);
            showResult({ status: "offline", message: "تعذر الاتصال بالسيرفر. تأكد من الإنترنت ثم حاول مرة أخرى." });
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

    function recentStatusLabel(status) {
        return {
            success: "تم الدخول",
            already_used: "مستخدم قبل كده",
            phone_already_used: "الرقم دخل قبل كده",
            wrong_event: "فعالية مختلفة",
            inactive: "الفعالية متوقفة",
            invalid: "تذكرة غير صالحة"
        }[status] || "مرفوض";
    }

    function renderRecentActivity(items) {
        if (!recentScansList) return;
        recentScansList.replaceChildren();
        if (!items.length) {
            appendText(recentScansList, "div", "recent-scans-empty", "لا توجد عمليات سكان حتى الآن.");
            return;
        }

        items.forEach(item => {
            const row = document.createElement("article");
            row.className = `recent-scan-item ${item.status === "success" ? "accepted" : "rejected"}`;

            const state = document.createElement("span");
            state.className = "recent-scan-state";
            state.textContent = item.status === "success" ? "✓" : "!";
            row.appendChild(state);

            const details = document.createElement("div");
            details.className = "recent-scan-details";
            appendText(details, "strong", "recent-scan-name", item.guestName || "تذكرة غير معروفة");
            if (item.seniorName)
                appendText(details, "span", "recent-scan-senior", `السينيور: ${item.seniorName}`);
            if (item.scannedByUsername)
                appendText(details, "span", "recent-scan-operator", `تمت بواسطة: ${item.scannedByUsername}`);
            appendText(details, "span", "recent-scan-message", item.message || "");
            row.appendChild(details);

            const meta = document.createElement("div");
            meta.className = "recent-scan-meta";
            appendText(meta, "span", `recent-scan-badge ${item.status === "success" ? "accepted" : "rejected"}`, recentStatusLabel(item.status));
            appendText(meta, "time", "recent-scan-time", formatTime(item.scannedAt));
            row.appendChild(meta);
            recentScansList.appendChild(row);
        });
    }

    async function refreshRecentActivity() {
        if (!eventId || !recentActivityUrl || !recentScansList || !navigator.onLine || document.hidden) return;
        try {
            const response = await fetch(`${recentActivityUrl}?eventId=${eventId}&take=${recentTake}`, {
                credentials: "same-origin",
                cache: "no-store"
            });
            if (!response.ok) return;
            renderRecentActivity(await response.json());
        } catch { /* Keep the current list visible if a refresh fails. */ }
    }

    startButton?.addEventListener("click", startScanner);
    stopButton?.addEventListener("click", stopScanner);
    torchButton?.addEventListener("click", toggleTorch);
    closeResultButton?.addEventListener("click", closeResult);
    openGuestSearchButton?.addEventListener("click", openGuestSearch);
    closeGuestSearchButton?.addEventListener("click", () => closeGuestSearch());
    guestSearchOverlay?.addEventListener("click", event => {
        if (event.target === guestSearchOverlay) closeGuestSearch();
    });
    guestSearchInput?.addEventListener("input", () => {
        if (seniorSearchInput) seniorSearchInput.value = "";
        if (searchTimer) window.clearTimeout(searchTimer);
        searchTimer = window.setTimeout(() => searchEntries(guestSearchInput, "guest"), 250);
    });
    seniorSearchInput?.addEventListener("input", () => {
        if (guestSearchInput) guestSearchInput.value = "";
        if (searchTimer) window.clearTimeout(searchTimer);
        searchTimer = window.setTimeout(() => searchEntries(seniorSearchInput, "senior"), 250);
    });
    recentLimitButtons.forEach(button => {
        button.addEventListener("click", () => {
            recentTake = Number(button.dataset.take) >= 20 ? 20 : 10;
            recentLimitButtons.forEach(item => item.classList.toggle("active", item === button));
            refreshRecentActivity();
        });
    });
    eventSelect?.addEventListener("change", () => {
        window.location.href = `/Scanner?eventId=${encodeURIComponent(eventSelect.value)}`;
    });
    window.addEventListener("online", () => { setConnectionState(); refreshStats(); refreshRecentActivity(); });
    window.addEventListener("offline", setConnectionState);
    document.addEventListener("visibilitychange", () => { if (!document.hidden) { refreshStats(); refreshRecentActivity(); } });
    document.addEventListener("keydown", event => {
        if (event.key === "Escape" && guestSearchOverlay && !guestSearchOverlay.hidden)
            closeGuestSearch();
    });

    setConnectionState();
    refreshStats();
    refreshRecentActivity();
    statsTimer = window.setInterval(() => { refreshStats(); refreshRecentActivity(); }, 15000);
    window.addEventListener("beforeunload", () => {
        if (statsTimer) window.clearInterval(statsTimer);
        if (scannerRunning) scanner.stop().catch(() => { });
    });
})();
