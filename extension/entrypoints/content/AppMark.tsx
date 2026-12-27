/** The small Veylo owl, with wider eyes for the 22 and 28 px overlays. */
export const AppMark = (props: { size: number }) => (
  <svg viewBox="0 0 16 16" width={props.size} height={props.size} aria-hidden="true">
    <path fill="#E95639" d="M1 1.5Q5 1.75 8 4Q11 1.75 15 1.5V7C15 11.25 12 13.5 8 14.5C4 13.5 1 11.25 1 7Z" />
    <path fill="#FFFFFF" d="M8 7C6.75 5 5 4.5 2.75 4.5V6.5C2.75 9 4.25 10.25 6.25 10.25L8 12L9.75 10.25C11.75 10.25 13.25 9 13.25 6.5V4.5C11 4.5 9.25 5 8 7Z" />
    <path fill="#311B22" d="M4 7.5a1.4 1.4 0 1 0 2.8 0a1.4 1.4 0 1 0-2.8 0ZM9.2 7.5a1.4 1.4 0 1 0 2.8 0a1.4 1.4 0 1 0-2.8 0Z" />
  </svg>
);
