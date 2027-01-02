// What the playing tool (tools/e2e/playtest.ts) concludes from the text and the pictures that it takes from the screen, and from the part
// names it is given. No browser is needed here, so playtest-judgement.test.ts proves it on given text and pixels.

/** Letters and digits only, with the shapes text recognition confuses (I, l, 1 and O, 0) made equal. */
export const plain = (text: string): string => text.toLowerCase().replaceAll(/[^a-z0-9]/gu, '').replaceAll(/[i1]/gu, 'l').replaceAll('0', 'o');

/** Whether a long label was read with one wrong letter, such as "Contigure". */
export const nearly = (read: string, wanted: string): boolean =>
    wanted.length >= 8 && read.length === wanted.length &&
    Array.from({ length: read.length }, (_, index) => read[index] !== wanted[index]).filter(Boolean).length === 1;

/** What the status line says of a Run. Unknown is every other text, an unread line included: only a known sentence proves that the Run goes on. */
export enum RunWords { GoesOn = 0, Over = 1, Unknown = 2 }

// ui/Workshop.cs (RunWords), ui/WorkshopFallenParts.cs, ui/WorkshopReasons.cs and ui/WorkshopLevels.cs write these. A stopped Run replaces
// each of them. What the line says of a goal can stay when the Run is over.
const goesOn = ['restores the starting arrangement', 'fell off the bench', 'Not solved yet', 'Solved. Go on to the next lesson', 'Solved. That was the last lesson'].map(words => plain(words)), over = plain('The Run is over after');
export function runWords(line: string): RunWords {
    const read = plain(line);
    if (saysFault(line)) return RunWords.Unknown;
    if (read.includes(over)) return RunWords.Over;
    return goesOn.some(words => read.includes(words)) ? RunWords.GoesOn : RunWords.Unknown;
}

// The refusals and defects of ui/WorkshopRejectionWords.cs, for the many sentences that are right while the player builds. A lesson's
// task stands on the same line, so a word that a task may use, such as "stopped", is not among them.
const faultWords = /went wrong|nothing changed|try again|cannot|could not|no longer|too large|does not|start inside|not possible|not clear whether|did not get through|outside the range|must be between|must be a whole number between|no more of these|no memory|keep up|damaged|reload the page|exception|error/iu;
export const saysFault = (line: string): boolean => faultWords.test(line);

const preparing = plain('The machine is still being prepared');
/** Whether the line, read after the press on Run, says that no Run will come. What ui/Workshop.cs says of a slow start names the reload
 *  of the page too, and is no fault. */
export const saysNoRun = (line: string): boolean => saysFault(line) && !plain(line).includes(preparing);

/** Whether the game says that it made the connection (ui/WorkshopConnections.cs). A refusal can end in "nothing was connected". */
export const saysConnected = (line: string): boolean => /^\s*connected:/iu.test(line);

/** The two ends of a connection, in the order in which the line names them. */
export enum LinkEnd { Gives = 0, Takes = 1 }
/** What the line must say at one end: the part, and its point too where the part has several alike, such as "Flipper, Strike". */
export interface MeantEnd { readonly end: LinkEnd; readonly words: string }
/** What is wrong with the line after a connection (ui/SocketWords.cs), or nothing: it must be made, between the two parts that were meant
 *  and to the points that were meant. The game may name either part first. Of a rope that lies over a Pulley it can also say that one end
 *  or both are loose (LooseWords in ui/WorkshopStrandWords.cs): then a click before the last one missed. */
export function connectionFault(line: string, parts: readonly [string, string], meant: readonly MeantEnd[]): string | undefined {
    if (!saysConnected(line)) return `the game said: ${line}`;
    if (plain(line).includes(plain('loose'))) return `the connection was meant to leave no end loose, but the game said: ${line}`;
    const ends = line.replace(/^\s*connected:/iu, '').split('.')[0].split(/\sto\s/iu);
    const wholes = ends.map(end => plain(end)), missed = meant.find(({ end, words }) => wholes[end] !== plain(words));
    if (missed !== undefined) return `the connection was meant to ${missed.end === LinkEnd.Gives ? 'start' : 'end'} at "${missed.words}", but the game said: ${line}`;
    // A point's own name follows that of its part after a comma.
    const joined = ends.map(end => plain(end.split(',')[0])).toSorted().join(' '), wanted = parts.map(part => plain(part)).toSorted().join(' ');
    return joined === wanted ? undefined : `the connection was meant to join ${parts.join(' and ')}, but the game said: ${line}`;
}

/** The one name that a row of the parts list shows, or none. A row that is not exactly a name can have one wrong letter, or up to two
 *  letters before the name, for which its icon was taken. When that fits more than one name, the row shows none of them for certain. */
function nameOn(row: string, names: readonly string[]): string | undefined {
    if (names.includes(row)) return row;
    const fitting = names.filter(name => nearly(row, name) || row.endsWith(name) && row.length <= name.length + 2);
    return fitting.length === 1 ? fitting[0] : undefined;
}
/** The names that no row shows. A row stands for one name only, so "Neither gate" does not stand for "Either gate" too. */
export function missingNames(rows: readonly string[], names: readonly string[]): readonly string[] {
    const known = names.map(name => plain(name)), shown = new Set(rows.map(row => nameOn(plain(row), known)));
    return names.filter(name => !shown.has(plain(name)));
}

/** The parts that a list such as "Hook, Bellows" names, in its order. The names are those of the parts list; capitals do not matter. */
export function partsNamed<T extends { readonly name: string }>(list: string, parts: readonly T[]): readonly T[] {
    return list.split(',').map(entry => {
        const wanted = entry.trim(), found = parts.find(part => part.name.toLowerCase() === wanted.toLowerCase());
        if (found === undefined) throw new Error(`No part in the parts list is called "${wanted}"; the list has: ${parts.map(part => part.name).join(', ')}.`);
        return found;
    });
}

/** The fraction of pixels that visibly differ between two pictures of one size, each given as four numbers a pixel. */
export function changedShare(before: Uint8Array, after: Uint8Array): number {
    if (before.length !== after.length) throw new Error(`The pictures differ in size: ${before.length / 4} and ${after.length / 4} pixels.`);
    let changed = 0;
    for (let i = 0; i < before.length; i += 4) {
        if (Math.abs(before[i] - after[i]) + Math.abs(before[i + 1] - after[i + 1]) + Math.abs(before[i + 2] - after[i + 2]) > 45) changed++;
    }
    return changed / (before.length / 4);
}

/** The frames of a filmed Run, each part of a picture read only when it is needed: a clip is too large to hold as pixels. */
export interface Filmed {
    readonly count: number;
    /** The place of the Run's clock, empty while the player builds, and the bench with all that stands on it, as four numbers a pixel. */
    readonly clock: (index: number) => Promise<Uint8Array>; readonly bench: (index: number) => Promise<Uint8Array>;
}
/** The frame since the start of the Run whose bench differs most from that start, among some two dozen, and how much of it differs. The
 *  Run begins when its clock appears: the page takes the guide lines of Build away in that same frame (RefreshToolVisibility in
 *  ui/WorkshopGuidance.cs), and compared with a frame that has them every part would seem to move. The button's words change earlier. */
export async function mostChanged(filmed: Filmed): Promise<{ readonly index: number; readonly changed: number }> {
    const empty = await filmed.clock(0);
    let start = 1;
    // The clock covers its whole place.
    while (start < filmed.count && changedShare(empty, await filmed.clock(start)) <= 0.5) start++;
    if (start >= filmed.count) throw new Error('The clip does not show the Run begin.');
    const step = Math.ceil((filmed.count - start) / 24), first = await filmed.bench(start);
    let most = { index: start, changed: 0 };
    for (let index = start + step; index < filmed.count; index += step) {
        const changed = changedShare(first, await filmed.bench(index));
        if (changed > most.changed) most = { index, changed };
    }
    return most;
}

/** What was built to film a part. */
export interface Shown {
    readonly words: string;
    /** Whether the part, or what was put with it, must be seen to move. */
    readonly mustMove: boolean;
    /** What was put there to move the part. It is in the picture too, so its own movement is part of the measured change. */
    readonly mover?: string;
}
/** Whether more of the bench's picture changed than a compressed clip changes by itself. Parts that stand still read under 0.005%, and the
 *  least movement filmed, the dial of a Motor, 0.07%. */
export const anythingMoved = (changed: number): boolean => changed > 0.0002;
/** What the report says of a filmed part. It throws when something had to move and nothing did. */
export function filmWords({ words, mustMove, mover }: Shown, changed: number): string {
    const counted = mover === undefined ? '' : `, the ${mover} itself included`;
    const said = `${words}; ${(changed * 100).toFixed(2)}% of the bench's picture changed${counted}`;
    if (mustMove && !anythingMoved(changed)) throw new Error(`Nothing moved: ${said}`);
    return said;
}

/** A fault the status line showed, and what the player had just done. */
export interface Fault { readonly after: string; readonly line: string }
export interface Check { readonly name: string; readonly passed: boolean; readonly detail: string; readonly picture: string }
/** What a check needs of the player. Both lists only grow. */
export interface Watched {
    readonly faults: readonly Fault[]; readonly consoleProblems: readonly string[];
    shot: (name: string) => Promise<unknown>; isBuilding: () => Promise<boolean>; reset: () => Promise<void>;
}

/** The checks of one play-through. Every fault and console problem fails one of them, whenever it arrives. */
export class CheckList {
    readonly checks: Check[] = [];
    /** How much of each player's lists is reported. It is carried from check to check, so nothing falls between two. */
    private readonly reported = new Map<Watched, { faults: number; problems: number }>();

    record(entry: Check): void {
        this.checks.push(entry);
        console.log(`${entry.passed ? 'ok  ' : 'FAIL'} ${entry.name}: ${entry.detail}`);
    }
    private unreported(player: Watched): readonly string[] {
        const from = this.reported.get(player) ?? { faults: 0, problems: 0 };
        this.reported.set(player, { faults: player.faults.length, problems: player.consoleProblems.length });
        return [...player.faults.slice(from.faults).map(fault => `after ${fault.after} the game said "${fault.line}"`), ...player.consoleProblems.slice(from.problems)];
    }
    /** One check: it fails on a thrown error, and on every fault or console problem since the check before. */
    async check(player: Watched, name: string, action: () => Promise<string>): Promise<void> {
        let detail = '', passed = true;
        try { detail = await action(); } catch (error) { passed = false; detail = error instanceof Error ? error.message : String(error); }
        const picture = `${String(this.checks.length + 1).padStart(2, '0')}-${name.replaceAll(/[^a-z0-9]+/giu, '-')}`;
        await player.shot(picture);
        const seen = this.unreported(player);
        this.record({ name, passed: passed && seen.length === 0, detail: [detail, ...seen].join('; '), picture: `${picture}.png` });
        // A stopped bench is stopped by the player, so one fault does not fail every later check.
        if (!await player.isBuilding()) await player.reset();
    }
    /** Fails for what arrived after a player's last check. Call it before the report is written, with every player that was opened. */
    finish(players: readonly Watched[]): void {
        for (const player of players) {
            const seen = this.unreported(player);
            if (seen.length > 0) this.record({ name: 'after the last check', passed: false, detail: seen.join('; '), picture: '' });
        }
    }
}
