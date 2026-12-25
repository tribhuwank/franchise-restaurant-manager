/**
 * Makes a phone photo small enough for a menu full of them: at most `max` pixels on its longer side, as a JPEG.
 * Drawing it again also turns it the right way up and drops the place it was taken, which phones save inside photos.
 */
export async function shrinkPhoto(file: Blob, max = 960): Promise<Blob> {
  const img = await createImageBitmap(file, { imageOrientation: "from-image" }).catch(() => null);
  if (!img) throw new Error("This picture can't be opened here. Try a JPEG or PNG photo.");
  const scale = Math.min(1, max / Math.max(img.width, img.height));
  const canvas = document.createElement("canvas");
  [canvas.width, canvas.height] = [Math.max(1, Math.round(img.width * scale)), Math.max(1, Math.round(img.height * scale))];
  const g = canvas.getContext("2d")!;
  g.fillStyle = "#fff"; // a see-through PNG would turn black in a JPEG
  g.fillRect(0, 0, canvas.width, canvas.height);
  g.imageSmoothingQuality = "high";
  g.drawImage(img, 0, 0, canvas.width, canvas.height);
  img.close();
  return new Promise((ok, no) => canvas.toBlob(b => (b ? ok(b) : no(new Error("This picture couldn't be saved. Try another."))), "image/jpeg", 0.85));
}
