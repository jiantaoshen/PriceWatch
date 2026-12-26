import type { DecimalValue, RecordId } from "@/lib/contracts";

export interface PriceAlert {
  id: RecordId;
  name: string | null;
  currency: string | null;
  price: DecimalValue | null;
  target_price: DecimalValue | null;
  status: string;
  error: string | null;
  created_at: string;
  sent_at: string | null;
}
