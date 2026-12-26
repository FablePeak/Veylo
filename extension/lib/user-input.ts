/** Whether the user made this event, not a script of the page: the menus' keys act on nothing else. */
export const fromUser = (e: Event): boolean => e.isTrusted;
