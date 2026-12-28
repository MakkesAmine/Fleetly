/** The middle square of a photo, light enough to travel: the original, and where it was taken, stay on the device. */
export async function squarePhoto(file: Blob, side = 480): Promise<Blob> {
  const image = await createImageBitmap(file);
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = side;
  const cut = Math.min(image.width, image.height);
  canvas.getContext('2d')!.drawImage(
    image,
    (image.width - cut) / 2,
    // A face is more often in the upper half
    (image.height - cut) / 3,
    cut,
    cut,
    0,
    0,
    side,
    side,
  );
  image.close();
  return new Promise((resolve, reject) =>
    canvas.toBlob(
      (blob) => (blob ? resolve(blob) : reject(new Error('This photo cannot be read.'))),
      'image/jpeg',
      0.86,
    ),
  );
}
