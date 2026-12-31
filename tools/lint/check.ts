// The one code check: npm run lint:check. check-tools.ts holds its tools.
import { start } from './start.ts';

await start('check', tools => tools.check);
