(function () {
    "use strict";

    const data = window.stageupTicketData;
    if (!data) return;

    const downloadButton = document.getElementById("downloadTicketBtn");
    const offlineStatus = document.getElementById("offlineStatus");

    function safeColor(value, fallback) {
        return /^#[0-9a-f]{6}$/i.test(value || "") ? value : fallback;
    }

    function roundedRect(ctx, x, y, width, height, radius) {
        const r = Math.min(radius, width / 2, height / 2);
        ctx.beginPath();
        ctx.moveTo(x + r, y);
        ctx.arcTo(x + width, y, x + width, y + height, r);
        ctx.arcTo(x + width, y + height, x, y + height, r);
        ctx.arcTo(x, y + height, x, y, r);
        ctx.arcTo(x, y, x + width, y, r);
        ctx.closePath();
    }

    function drawCentered(ctx, text, y, maxWidth, font, color) {
        ctx.save();
        ctx.font = font;
        ctx.fillStyle = color;
        ctx.textAlign = "center";
        ctx.textBaseline = "middle";
        ctx.direction = /[\u0600-\u06ff]/.test(text || "") ? "rtl" : "ltr";
        let value = String(text || "");
        if (ctx.measureText(value).width > maxWidth) {
            while (value.length > 1 && ctx.measureText(value + "…").width > maxWidth) {
                value = value.slice(0, -1);
            }
            value += "…";
        }
        ctx.fillText(value, 540, y);
        ctx.restore();
    }

    async function loadImage(url) {
        const response = await fetch(url, { cache: "force-cache" });
        if (!response.ok) throw new Error("Image could not be loaded");
        const blob = await response.blob();
        const objectUrl = URL.createObjectURL(blob);
        try {
            const image = new Image();
            image.src = objectUrl;
            await image.decode();
            return image;
        } finally {
            setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
        }
    }

    async function createTicketImage() {
        const canvas = document.createElement("canvas");
        canvas.width = 1080;
        canvas.height = 1600;
        const ctx = canvas.getContext("2d");
        const primary = safeColor(data.primaryColor, "#ff00cc");
        const secondary = safeColor(data.secondaryColor, "#333399");

        const background = ctx.createLinearGradient(0, 0, 1080, 1600);
        background.addColorStop(0, "#0f0c29");
        background.addColorStop(1, "#302b63");
        ctx.fillStyle = background;
        ctx.fillRect(0, 0, canvas.width, canvas.height);

        ctx.save();
        ctx.shadowColor = "rgba(0,0,0,.45)";
        ctx.shadowBlur = 35;
        roundedRect(ctx, 70, 60, 940, 1480, 48);
        ctx.fillStyle = "rgba(255,255,255,.07)";
        ctx.fill();
        ctx.restore();

        const accent = ctx.createLinearGradient(70, 0, 1010, 0);
        accent.addColorStop(0, primary);
        accent.addColorStop(1, secondary);
        ctx.fillStyle = accent;
        roundedRect(ctx, 70, 60, 940, 18, 9);
        ctx.fill();

        let headingY = 155;
        if (data.logoUrl) {
            try {
                const logo = await loadImage(data.logoUrl);
                const ratio = Math.min(300 / logo.naturalWidth, 120 / logo.naturalHeight);
                const width = logo.naturalWidth * ratio;
                const height = logo.naturalHeight * ratio;
                ctx.drawImage(logo, (1080 - width) / 2, 105, width, height);
                headingY = 250;
            } catch (_) {
                // The ticket remains downloadable if an optional event logo is unavailable.
            }
        }

        drawCentered(ctx, data.visualMessage, headingY, 830, "700 30px Segoe UI", primary);
        drawCentered(ctx, data.guestName, headingY + 90, 850, "700 58px Segoe UI", "#ffffff");
        drawCentered(ctx, data.eventName, headingY + 158, 820, "600 30px Segoe UI", "#d9d7ff");

        const qr = await loadImage(data.qrUrl);
        const qrY = headingY + 225;
        roundedRect(ctx, 215, qrY, 650, 650, 36);
        ctx.fillStyle = "#ffffff";
        ctx.fill();
        ctx.drawImage(qr, 250, qrY + 35, 580, 580);

        let detailsY = qrY + 720;
        drawCentered(ctx, `📅 ${data.date}${data.time ? "   •   🕒 " + data.time : ""}`, detailsY, 830, "600 29px Segoe UI", "#ffffff");
        drawCentered(ctx, `📍 ${data.location}`, detailsY + 58, 830, "500 27px Segoe UI", "#d8d8e8");
        drawCentered(ctx, `Guest of ${data.seniorName}`, detailsY + 125, 830, "500 25px Segoe UI", "#b8b6cc");

        ctx.strokeStyle = "rgba(255,255,255,.18)";
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.moveTo(180, detailsY + 180);
        ctx.lineTo(900, detailsY + 180);
        ctx.stroke();
        drawCentered(ctx, "Please present this QR code at the entrance", detailsY + 230, 820, "600 25px Segoe UI", "#ffffff");
        drawCentered(ctx, "Powered by StageUP", 1480, 820, "600 23px Segoe UI", "rgba(255,255,255,.6)");

        return new Promise((resolve, reject) => {
            canvas.toBlob(blob => blob ? resolve(blob) : reject(new Error("Image could not be created")), "image/png");
        });
    }

    downloadButton?.addEventListener("click", async () => {
        const originalText = downloadButton.innerHTML;
        downloadButton.disabled = true;
        downloadButton.textContent = "Preparing image…";
        try {
            const blob = await createTicketImage();
            const url = URL.createObjectURL(blob);
            const link = document.createElement("a");
            const safeName = String(data.guestName || "Guest").replace(/[^\p{L}\p{N}._-]+/gu, "-");
            link.href = url;
            link.download = `StageUP-Ticket-${safeName}.png`;
            document.body.appendChild(link);
            link.click();
            link.remove();
            setTimeout(() => URL.revokeObjectURL(url), 3000);
            downloadButton.textContent = "✓ Ticket image downloaded";
            setTimeout(() => { downloadButton.innerHTML = originalText; }, 2500);
        } catch (error) {
            console.error(error);
            downloadButton.textContent = "Could not download — try again";
            setTimeout(() => { downloadButton.innerHTML = originalText; }, 3000);
        } finally {
            downloadButton.disabled = false;
        }
    });

    async function enableOfflineTicket() {
        if (!("serviceWorker" in navigator)) {
            offlineStatus.textContent = "Download the image to keep your ticket offline.";
            return;
        }

        try {
            const registration = await navigator.serviceWorker.register("/ticket-sw.js", { scope: "/" });
            await navigator.serviceWorker.ready;

            const onMessage = event => {
                if (event.data?.type !== "TICKET_CACHED" || event.data?.token !== data.token) return;
                offlineStatus.textContent = event.data.ok
                    ? "✓ Ticket saved for offline use"
                    : "Download the image to keep your ticket offline.";
                offlineStatus.classList.toggle("ready", event.data.ok);
                navigator.serviceWorker.removeEventListener("message", onMessage);
            };
            navigator.serviceWorker.addEventListener("message", onMessage);

            const worker = registration.active || registration.waiting || registration.installing;
            worker?.postMessage({
                type: "CACHE_TICKET",
                token: data.token,
                pageUrl: window.location.href,
                qrUrl: new URL(data.qrUrl, window.location.origin).href,
                logoUrl: data.logoUrl ? new URL(data.logoUrl, window.location.origin).href : ""
            });
        } catch (error) {
            console.error("Offline ticket setup failed:", error);
            offlineStatus.textContent = "Download the image to keep your ticket offline.";
        }
    }

    enableOfflineTicket();
})();
