// Makes a clip of the frames that Chrome took of the game, in the player's spare page and after the Run, so that it cannot slow the game.
// Playwright's own clip is not used: about one in eighty of Chrome's frames holds only the strip of the page that had just changed, and
// that clip shows such a strip as a grey flash, which the game never drew.
import type { Page } from 'playwright';

/** A picture of the page as a JPEG, and when it was taken (ms). */
export interface Frame { readonly data: Buffer; readonly timestamp: number }
interface Size { readonly width: number; readonly height: number }

/** The frames that show the whole page. */
export async function wholeFrames(spare: Page, frames: readonly Frame[], { width, height }: Size): Promise<readonly Frame[]> {
    const whole = await spare.evaluate(async ({ pictures, across, down }) => {
        const kept: boolean[] = [];
        for (const picture of pictures) {
            const image = new Image(); image.src = `data:image/jpeg;base64,${picture}`; await image.decode();
            kept.push(image.width === across && image.height === down);
        }
        return kept;
    }, { pictures: frames.map(frame => frame.data.toString('base64')), across: width, down: height });
    return frames.filter((_, index) => whole[index]);
}

/** Plays the frames at the pace at which they were taken, and has Chrome record that as an MP4 file. */
export async function clipOf(spare: Page, frames: readonly Frame[], { width, height }: Size): Promise<Buffer> {
    const start = frames[0].timestamp;
    const shown = frames.map(({ data, timestamp }) => ({ picture: data.toString('base64'), at: timestamp - start }));
    return Buffer.from(await spare.evaluate(async ({ pictures, across, down }) => {
        const canvas = document.createElement('canvas'); canvas.width = across; canvas.height = down;
        const context = canvas.getContext('2d');
        if (context === null) throw new Error('No 2D canvas to play a clip on.');
        const recorder = new MediaRecorder(canvas.captureStream(), { mimeType: 'video/mp4', videoBitsPerSecond: 8_000_000 }), pieces: Blob[] = [];
        recorder.addEventListener('dataavailable', event => { pieces.push(event.data); });
        const stopped = new Promise(resolve => { recorder.addEventListener('stop', resolve, { once: true }); });
        recorder.start();
        const begun = performance.now();
        for (const { picture, at } of pictures) {
            const image = new Image(); image.src = `data:image/jpeg;base64,${picture}`; await image.decode();
            await new Promise(resolve => { setTimeout(resolve, begun + at - performance.now()); });
            context.drawImage(image, 0, 0);
        }
        // The last frame too is shown for a moment before the end.
        await new Promise(resolve => { setTimeout(resolve, 100); });
        recorder.stop(); await stopped;
        const reader = new FileReader();
        const read = await new Promise<string>((resolve, reject) => {
            reader.addEventListener('load', () => {
                if (typeof reader.result === 'string') resolve(reader.result);
                else reject(new Error('The recorded clip was not read as text.'));
            });
            reader.addEventListener('error', () => { reject(new Error('Cannot read the recorded clip.')); });
            reader.readAsDataURL(new Blob(pieces));
        });
        return read.slice(read.indexOf(',') + 1);
    }, { pictures: shown, across: width, down: height }), 'base64');
}
