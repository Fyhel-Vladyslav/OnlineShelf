const MAX_SIDE = 1600;
const QUALITY = 0.88;

export type ResizedImage = { blob: Blob; fileName: string };

/**
 * Стискає фото до ≤ 1600 px по довшій стороні й перекодовує в JPEG. Канвас малює зображення з урахуванням
 * EXIF-орієнтації (`imageOrientation: 'from-image'`), тож орієнтація «запікається», а метадані зникають.
 * PNG з прозорістю заливається білим, бо JPEG альфа-каналу не має.
 */
export const resizeImage = async (file: File): Promise<ResizedImage> => {
  const bitmap = await createImageBitmap(file, { imageOrientation: "from-image" });
  try {
    const scale = Math.min(1, MAX_SIDE / Math.max(bitmap.width, bitmap.height));
    const width = Math.max(1, Math.round(bitmap.width * scale));
    const height = Math.max(1, Math.round(bitmap.height * scale));

    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const ctx = canvas.getContext("2d");
    if (!ctx) throw new Error("Canvas is not available");
    ctx.fillStyle = "#ffffff";
    ctx.fillRect(0, 0, width, height);
    ctx.drawImage(bitmap, 0, 0, width, height);

    const blob = await new Promise<Blob>((resolve, reject) =>
      canvas.toBlob((b) => (b ? resolve(b) : reject(new Error("Encoding failed"))), "image/jpeg", QUALITY));

    const baseName = file.name.replace(/\.[^.]+$/, "") || "photo";
    return { blob, fileName: `${baseName}.jpg` };
  } finally {
    bitmap.close();
  }
};
