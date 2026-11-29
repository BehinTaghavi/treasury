import { installDictation } from '@treasury/ui-kit'

/**
 * The microphone on every treasury text box (owner's report of 28 Nov 2026, items 4 and 11), installed once for the whole page so
 * the screens loaded from the micro-frontends get it too. It listens in the language the screen is shown in.
 */
export default defineNuxtPlugin(() => {
  const { locale } = useShell()
  installDictation(() => locale.value)
})
