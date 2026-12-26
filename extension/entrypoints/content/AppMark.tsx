/**
 * The Veylo mark: a white V on a blue rounded square, the same shape as the tray icon (src/Veylo/Tray/TrayPicture.cs).
 */
export const AppMark = (props: { size: number }) => (
  <svg viewBox="0 0 32 32" width={props.size} height={props.size} aria-hidden="true">
    <rect width="32" height="32" rx="7" fill="#0067C0" />
    <path d="M7.5 8.5 L16 23.6 L24.5 8.5" fill="none" stroke="#FFFFFF" stroke-width="4.4" stroke-linecap="round" stroke-linejoin="round" />
  </svg>
);
