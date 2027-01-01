// Short clips of single parts for the playtest report: each part is built with what makes it move, seen from nearer, and filmed in a Run.
import type { Shown } from '../runtime/playtest-judgement.ts';
import { Axis } from './playtest-camera.ts';
import { ConnectionTool, MenuButton } from './playtest-player.ts';
import type { Clip, Player, ShippedPart } from './playtest-player.ts';

/** How a part is shown: what was built, said for the report, and how a player builds it on the empty bench. */
interface SetUp extends Shown { readonly build: (player: Player, id: string) => Promise<void> }

const alone: SetUp = { words: 'no set-up: shown alone', mustMove: false, build: async (player, id) => { await player.stand(id, 0); } };
const byItself: SetUp = { words: 'standing by itself', mustMove: true, build: alone.build };
const hungUp: SetUp = { words: 'placed above the bench', mustMove: true, build: async (player, id) => { await player.place(id, 0, 2.5); } };
const onBattery: SetUp = {
    words: 'wired to a Battery', mustMove: true,
    build: async (player, id) => { await player.connect(ConnectionTool.Power, await player.stand('battery', -2.5), await player.stand(id, 0.5)); },
};
/** Something falls on the part, a little to the left of its middle where that is what moves it. What falls is placed first: a click on a
 *  place that the part already takes would put it beside the part. */
const under = (ball: string, name: string, aside = 0, height = 2.8): SetUp => ({
    words: `under a ${name}`, mustMove: true, mover: name,
    build: async (player, id) => { await player.place(ball, aside, height); await player.stand(id, 0); },
});
/** The part hangs on a rope from an anchor that is not above it, so it swings. The rope is tied this far above the part's own middle. */
const onRope = (height: number, anchorHeight: number, tie = 0): SetUp => ({
    words: 'on a rope from a Rope anchor to one side of it', mustMove: true,
    build: async (player, id) => {
        const anchor = await player.place('rope_anchor', 0, anchorHeight), part = await player.place(id, 1.5, height);
        await player.connect(ConnectionTool.Rope, { ...part, at: [1.5, height + tie, 0] }, anchor);
    },
});
/** A Weight hangs on one side of the part, and the lighter Hook on the other. */
const betweenLoads: SetUp = {
    words: 'with a Weight and a Hook on the two ends of its rope', mustMove: true, mover: 'Weight',
    build: async (player, id) => {
        const weight = await player.place('weight', -1.2, 2), hook = await player.place('hook', 1.2, 0.6);
        await player.connect(ConnectionTool.Rope, weight, await player.place(id, 0, 3.5), hook);
    },
};
/** The door has room to open below it, and the ball is over its loose end. */
const raised: SetUp = {
    words: 'above the bench and under a Bowling ball', mustMove: true, mover: 'Bowling ball',
    build: async (player, id) => { await player.place('bowling', 0.2, 3.4); await player.place(id, 0, 1.8); },
};
const tilted: SetUp = {
    words: 'tilted, under a Basketball', mustMove: true, mover: 'Basketball',
    build: async (player, id) => { await player.place('ball', -0.8, 2.5); await player.turn(await player.place(id, 0, 1), Axis.Z, -20); },
};
/** The ball rolls down the Ramp into the first of four parts, and each topples the next. */
const inRow: SetUp = {
    words: 'the first of four in a row, with a Basketball that rolls down a Ramp into it', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.place('ball', -3.5, 1.5);
        await player.turn(await player.place('ramp', -2.4, 0.2), Axis.Z, -20);
        for (const x of [0, 0.7, 1.4, 2.1]) await player.stand(id, x);
    },
};
const onSlope: SetUp = {
    words: 'above a tilted Ramp', mustMove: true,
    build: async (player, id) => { await player.place(id, -0.8, 2); await player.turn(await player.place('ramp', 0, 1), Axis.Z, -20); },
};
/** The cup catches the ball and lifts it, and the ball falls back. To stay on the perch it must come in as in ImpactScoopTests, from Ramps
 *  that stand within a centimetre or so; this player places them only to 0.1 m. */
const runUp: SetUp = {
    words: 'at the end of two tilted Ramps and a level one, with a Basketball above them that it lifts but does not keep', mustMove: true, mover: 'Basketball',
    build: async (player, id) => {
        await player.place('ball', -5.6, 4);
        await player.turn(await player.place('ramp', -4.8, 2.75), Axis.Z, -35);
        await player.turn(await player.place('ramp', -2.07, 1.48), Axis.Z, -15);
        await player.place('ramp', 0.94, 1.06);
        await player.place(id, 3, 2.1);
    },
};

/** What is built to show each part, by part id. A part that is not here is shown alone, and the report says so. */
const setUps: ReadonlyMap<string, SetUp> = new Map([
    ...['ball', 'baseball', 'bowling', 'cannonball', 'pool_ball', 'soccer', 'tennis', 'weight'].map(id => [id, hungUp] as const),
    ...['balloon', 'fan'].map(id => [id, byItself] as const),
    ...['motor', 'mixer', 'powered_gate'].map(id => [id, onBattery] as const),
    ...['spring', 'trampoline', 'bumper', 'switch', 'pressure_plate'].map(id => [id, under('ball', 'Basketball')] as const),
    ...['impact_lever', 'tipsy_platform'].map(id => [id, under('bowling', 'Bowling ball', -0.8)] as const),
    ...['mouse_motor', 'weight_tray', 'rack_pinion'].map(id => [id, under('bowling', 'Bowling ball')] as const),
    ['domino', inRow],
    ['basket', under('ball', 'Basketball', 0, 1.4)],
    ['hook', onRope(1.5, 3)],
    ['hanging_bucket', onRope(0.5, 3.6, 1.585)],
    ['cage', onRope(0.9, 3.6)],
    ['pulley', betweenLoads],
    ['trap_door', raised],
    ['ramp', tilted],
    ['passive_wheel', onSlope],
    ['passive_impact_scoop', runUp],
]);

export interface Film extends Clip { readonly part: ShippedPart; readonly setUp: Shown }

/** Empties the Free workshop, builds the part there and films a Run from just before its start. The film is handed over as soon as it is
 *  written, so the report has it also when the game fails afterwards. The opening view keeps its angle; only its distance changes. */
export async function filmPart(player: Player, part: ShippedPart, made: (film: Film) => void): Promise<Film> {
    const setUp = setUps.get(part.id) ?? alone;
    await player.menuTop(MenuButton.StartAgain);
    await player.menuTop(MenuButton.ResetCamera);
    await setUp.build(player, part.id);
    await player.lookCloser(8);
    const film = { ...await player.filmRun(`film-${part.id}`), part, setUp };
    made(film);
    await player.checkRun(`filming ${part.name}`);
    await player.reset();
    await player.menuTop(MenuButton.ResetCamera);
    return film;
}
