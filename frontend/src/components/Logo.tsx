/**
 * The logo: three fields side by side, the yellow one with its lanes. Below 34 pixels the lanes would blur, so the small
 * version leaves them out. It takes the text colour for the green fields.
 */
export function Logo({
  size,
  className,
}: {
  size: number;
  className?: string;
}) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 32 32"
      strokeWidth="2.6"
      strokeLinejoin="round"
      aria-hidden
      className={className}
    >
      <g fill="currentColor" stroke="currentColor">
        <path d="M3.9 7.13L13.24 5.92L9.69 26.65L5.5 26.3Z" />
        <path d="M27.36 17.62L26.78 28.09L14.99 27.1L15.99 21.23Z" />
      </g>
      <g fill="#ffd02e" stroke="#ffd02e">
        {size < 34 ? (
          <path d="M18.74 5.21L28.12 3.99L27.67 11.96L17 15.35Z" />
        ) : (
          <g strokeWidth="1.6">
            <path d="M18.31 4.76L18.39 4.75L17.07 15.85L16.37 16.07Z" />
            <path d="M21.2 4.38L22.96 4.15L21.75 14.37L19.95 14.94Z" />
            <path d="M25.77 3.79L28.65 3.42L28.15 12.33L24.62 13.45Z" />
          </g>
        )}
      </g>
    </svg>
  );
}
