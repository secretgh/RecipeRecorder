// Reads the text in a recipe photo in the browser (returns [{ text, height }] per line) with Tesseract.js (free, no key, no server).
// Tesseract.js and its English language data load from a CDN the first time this is used.
window.recipeOcr = (function () {
    const MAX_SIDE = 2000;

    // Large phone photos make OCR slow without making it more accurate, so shrink them first.
    async function scale(blob) {
        const bitmap = await createImageBitmap(blob); // honors the photo's EXIF rotation
        const ratio = Math.min(1, MAX_SIDE / Math.max(bitmap.width, bitmap.height));
        const canvas = document.createElement('canvas');
        canvas.width = Math.round(bitmap.width * ratio);
        canvas.height = Math.round(bitmap.height * ratio);
        const ctx = canvas.getContext('2d');
        ctx.fillStyle = '#ffffff';
        ctx.fillRect(0, 0, canvas.width, canvas.height);
        ctx.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
        bitmap.close();
        return await new Promise(resolve => canvas.toBlob(resolve, 'image/jpeg', 0.92));
    }

    return {
        // streamRef is a DotNetStreamReference holding the image bytes.
        recognize: async function (streamRef, contentType) {
            if (typeof Tesseract === 'undefined') {
                throw new Error('The text reader could not be loaded. Check your internet connection.');
            }
            const buffer = await streamRef.arrayBuffer();
            const blob = await scale(new Blob([buffer], { type: contentType || 'image/jpeg' }));
            const worker = await Tesseract.createWorker('eng');
            try {
                const result = await worker.recognize(blob);
                // Lines with their height, so large text (titles) can be told from body text.
                const lines = (result.data.lines || []).map(l => ({ text: (l.text || '').trim(), height: l.bbox.y1 - l.bbox.y0 }));
                if (lines.length) return lines;
                return (result.data.text || '').split('\n').map(text => ({ text, height: 0 }));
            } finally {
                await worker.terminate();
            }
        }
    };
})();
