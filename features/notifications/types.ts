import type { DecimalValue, RecordId } from "@/lib/contracts";

export interface PriceAlert {
  id: RecordId;
  name: string | null;
  currency: string | null;
  unit_price: DecimalValue;
  target_unit_price: DecimalValue;
  status: string;
  error: string | null;
  created_at: string;
  sent_at: string | null;
}
