export interface TableCell {
  column: number;
  header: string;
  unit?: string;
  kind: 'number' | 'date' | 'text' | 'blank' | 'boolean' | 'formula';
  formula?: string;
  reliability?: 'verified' | 'missing' | 'stale' | 'unverified';
  hidden?: boolean;
  format?: string;
  raw: string;
  value: string | number | boolean | null;
  display: string;
}
