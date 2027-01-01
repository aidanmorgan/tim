// Short clips of single parts for the playtest report: each part is built with what makes it move, seen from nearer, and filmed in a Run.
import { Axis } from './playtest-camera.ts';
import { ConnectionTool, MenuButton } from './playtest-player.ts';
import type { Clip, Player, ShippedPart } from './playtest-player.ts';

/** How a part is shown: what the report says of it, and how a player builds it on the empty bench. */
interface SetUp { readonly words: string; readonly build: (player: Player, id: string) => Promise<void> }

const alone: SetUp = { words: 'no set-up: shown alone', build: async (player, id) => { await player.stand(id, 0); } };
const byItself: SetUp = { words: 'moves by itself', build: alone.build };
const falls: SetUp = { words: 'falls on the bench', build: async (player, id) => { await player.place(id, 0, 2.5); } };
const onBattery: SetUp = {
    words: 'runs on a Battery',
    build: async (player, id) => { await player.connect(ConnectionTool.Power, await player.stand('battery', -2.5), await player.stand(id, 0.5)); },
};
/** Something falls on the part, a little to the left of its middle where that is what moves it. What falls is hung up first: a click on a
 *  place that the part already takes would put it beside the part. */
const struckBy = (ball: string, name: string, aside = 0): SetUp => ({
    words: `a ${name} falls on it`,
    build: async (player, id) => { await player.place(ball, aside, 2.8); await player.stand(id, 0); },
});
/** The part hangs on a rope from an anchor that is not above it, so it swings. */
const hangs: SetUp = {
    words: 'swings on a rope from a Rope anchor',
    build: async (player, id) => {
        const anchor = await player.place('rope_anchor', 0, 3);
        await player.connect(ConnectionTool.Rope, await player.place(id, 1.5, 1.5), anchor);
    },
};
const slope: SetUp = {
    words: 'tilted, and a Basketball rolls down it',
    build: async (player, id) => { await player.place('ball', -0.8, 2.5); await player.turn(await player.place(id, 0, 1), Axis.Z, -20); },
};

/** What makes each part move, by part id. A part that is not here is shown alone, and the report says so. */
const setUps: ReadonlyMap<string, SetUp> = new Map([
    ...['ball', 'baseball', 'bowling', 'cannonball', 'pool_ball', 'soccer', 'tennis', 'weight'].map(id => [id, falls] as const),
    ...['balloon', 'fan'].map(id => [id, byItself] as const),
    ...['motor', 'mixer', 'powered_gate'].map(id => [id, onBattery] as const),
    ...['spring', 'trampoline', 'bumper', 'switch', 'pressure_plate'].map(id => [id, struckBy('ball', 'Basketball')] as const),
    ...['impact_lever', 'tipsy_platform'].map(id => [id, struckBy('bowling', 'Bowling ball', -0.8)] as const),
    ['mouse_motor', struckBy('bowling', 'Bowling ball')],
    ['hook', hangs],
    ['ramp', slope],
]);

export interface Film extends Clip { readonly part: ShippedPart; readonly setUp: string }

/** Empties the Free workshop, builds the part there and films a Run from just before its start. The opening view keeps its angle; only its
 *  distance changes. */
export async function filmPart(player: Player, part: ShippedPart): Promise<Film> {
    const setUp = setUps.get(part.id) ?? alone;
    await player.menuTop(MenuButton.StartAgain);
    await player.menuTop(MenuButton.ResetCamera);
    await setUp.build(player, part.id);
    await player.lookCloser(8);
    const clip = await player.filmRun(`film-${part.id}`);
    await player.checkRun(`filming ${part.name}`);
    await player.reset();
    await player.menuTop(MenuButton.ResetCamera);
    return { ...clip, part, setUp: setUp.words };
}
