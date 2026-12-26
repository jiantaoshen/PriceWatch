import type { DecimalValue, RecordId } from "@/lib/contracts";

export interface PriceAlert {
  id: RecordId;
  name: string;
  currency: string;
  price: DecimalValue;
  target_price: DecimalValue;
  status: string;
  error: string | null;
  created_at: string;
  sent_at: string | null;
}
