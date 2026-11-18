import { Group, Text } from "@mantine/core";

/** A legend entry: a coloured line sample and its meaning. */
export interface LegendItem {
  color: string;
  label: string;
  dashed?: boolean;
  dotted?: boolean;
}

/** Explains the colours of a map in words, so that the map is not the only way to tell them apart. */
export function MapLegend({ items }: { items: LegendItem[] }) {
  return (
    <Group component="ul" gap="md" p={0} m={0} style={{ listStyle: "none" }}>
      {items.map((item) => (
        <Group component="li" key={item.label} gap={6} wrap="nowrap">
          <span
            aria-hidden
            style={{
              display: "inline-block",
              width: 20,
              borderTop: `3px ${item.dotted ? "dotted" : item.dashed ? "dashed" : "solid"} ${item.color}`,
            }}
          />
          <Text size="sm">{item.label}</Text>
        </Group>
      ))}
    </Group>
  );
}
