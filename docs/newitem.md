# Create a product from chat

In the read-only demo, choose an example to see a product preview, confirmation and a **View product** link. Try **Fill in a missing name** or **Adjust the target price** to see how to revise a draft.

To create your own product, start the local app with `npm run dev` and open **Chat**. All store URLs in this guide and the demo use the reserved `.example` domain. Replace them with real product links for local tracking.

## Create a draft

Start a message with `newitem:` and include one HTTP or HTTPS link, a name and a positive target price.

```text
newitem: https://paperbay.example/products/notebook Notebook target price is 100
```

The preview shows **Notebook**, store **paperbay**, the full URL and a target of **100 kr**. The store comes from the domain. Currency defaults to SEK. Nothing has been saved to Products yet.

Answer any missing-field question in the same conversation. For example, reply `Notebook` when asked for a name. A new `newitem:` replaces the pending draft. With no draft, other messages go to normal chat.

## Edit the preview

Each edit uses the **latest preview**. The target is the total price of the listing.

| Message | Effect |
| --- | --- |
| `price 40 kr` or `target price换成40kr` | Set the target to 40 kr |
| `price -20%` | Lower the current target by 20% |
| `price +12.5%` | Raise the current target by 12.5% |
| `name: Paper notebook` | Rename the product |

Starting from **100 kr**, send these messages in order to edit the target in natural language.

1. `这个价格有点贵，降低20%，其他不变。` gives **80 kr**.
2. `Increase the price by 12.5%.` gives **90 kr**.

To change the store and price together, try `把网页换成https://inklane.example/products/notebook-40，同时target price换成40kr`. The store becomes **inklane** and the target becomes **40 kr**. The name stays the same.

## Confirm or cancel

- Review the entire preview. Reply `yes`, `ok`, `可` or `可以` on its own to save the product and source. **View product** opens its details.
- A message such as `yes, but change price to 30` requests another preview. If another tab changes the draft, review the new preview and confirm again.
- Reply `cancel`, `no` or `取消` to discard the draft.

## How edits work

C# handles simple commands directly and extracts the URL before looking for numbers. For conversational requests, the local model proposes structured changes, such as a percentage decrease. It sees a placeholder for the link and cannot authorize a save.

C# checks the requested amounts against the message and calculates the result. Adjusted prices are rounded to four decimal places and must stay positive. If an adjustment fails validation, the previous draft stays in place. Check the preview and try a simpler command.

If the model is unavailable, use one short command per message, such as `price -20%` or `price 40 kr`. These commands work offline without model inference.

## Storage and retries

Chat keeps previews in the AI database. Reopen the conversation to continue. After confirmation, the local PriceWatch API saves the product and source together. The new item is eligible for the next check. Creating it does not start a scrape or change the schedule.

If PriceWatch rejects the product details, correct the draft and confirm the revised preview. Repeating `ok` alone will not submit the rejected draft again. If the service is unavailable or access is denied, the preview stays open. Start both backends with `npm run dev` so they share the temporary key, then confirm again.

If the save result is unknown, check **Products** and reply `ok` in the same conversation to retry with the same product ID. A later unsuccessful retry keeps that ID and the original draft locked. Cancelling stops retries and cannot undo a completed write.
