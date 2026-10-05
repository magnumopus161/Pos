let active = null;
export function stop() {
    if (!active) return;
    active.cancelled = true;
    active.stream?.getTracks().forEach(track => track.stop());
    active.video.srcObject = null;
    active = null;
}
export async function scan(id) {
    stop();
    if (!window.BarcodeDetector || !navigator.mediaDevices?.getUserMedia) throw new Error('QR scanner unavailable');
    const formats = await BarcodeDetector.getSupportedFormats();
    if (!formats.includes('qr_code')) throw new Error('QR scanner unavailable');
    const video = document.getElementById(id);
    if (!video) throw new Error('Camera surface unavailable');
    const session = { video, stream: null, cancelled: false };
    active = session;
    try {
        session.stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false });
        if (session.cancelled) return null;
        video.srcObject = session.stream;
        await video.play();
        const detector = new BarcodeDetector({ formats: ['qr_code'] });
        const deadline = Date.now() + 120000;
        while (!session.cancelled && Date.now() < deadline) {
            const results = await detector.detect(video);
            if (results.length) {
                const value = results[0].rawValue;
                if (typeof value !== 'string' || value.length > 1024) throw new Error('QR payload too large');
                return value;
            }
            await new Promise(resolve => setTimeout(resolve, 150));
        }
        return null;
    } finally {
        session.stream?.getTracks().forEach(track => track.stop());
        if (active === session) stop();
    }
}
