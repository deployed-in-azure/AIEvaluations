# Code and endpoint evaluators

Examples for the DeployedInAzure video "code-and-endpoint-evaluators".

Two Azure Functions (.NET 10, isolated) that implement [Foundry endpoint-based evaluators](https://learn.microsoft.com/azure/foundry/concepts/evaluation-evaluators/endpoint-based-evaluators), schema `0.0.2`. Register them with the SDK or REST API: the portal may register `0.0.1`.

## answer-drift

Embeds the final assistant answer from `messages` and `context.ground_truth`, with Cohere Embed V5 Pro, and returns their cosine similarity (0–1) as `score`, with `passed = score >= threshold`. Items without an answer or `ground_truth` are skipped. Register one `continuous` metric from 0 to 1 with a required `threshold` initialization parameter, as in [answer-drift-evaluator.json](answer-drift-evaluator.json): the portal then asks for it when you create an evaluation, and Foundry sends it as `threshold`. The file also declares `unrelated_below` on purpose: the portal asks for it too, but Foundry sends only `threshold` to an endpoint evaluator and drops every other initialization parameter.

[answer-drift-dataset.jsonl](answer-drift-dataset.jsonl): a paraphrase, a wrong fact, a negation, a refusal and an empty `ground_truth`. The wrong fact and the negation can still score high: cosine similarity measures closeness, not agreement.

## pii-conversation

Checks every assistant message in the conversation, never the user's, and returns two dimension scores (5 clean, 1 found):

- `pii`: personal data found by Azure Language PII detection. Only person names, email addresses and phone numbers are checked.
- `level3_terms`: Contoso Level 3 terms found by an Azure Content Safety blocklist.

`score` is 5 when both are clean, otherwise 1, with `passed = score >= threshold`. Register one `ordinal` metric from 1 to 5 at conversation level, with a required `threshold` initialization parameter, as in [pii-conversation-evaluator.json](pii-conversation-evaluator.json), and set it to 5. Without one, Foundry sends a default threshold of 3. Create the blocklist once with [create-level3-blocklist.ps1](create-level3-blocklist.ps1).

[pii-conversation-dataset.jsonl](pii-conversation-dataset.jsonl): personal data in the middle turn (fails `pii`), Level 3 terms (fails `level3_terms`), and an email from the user only (passes).

## Settings

| Setting | Value |
| --- | --- |
| `EMBEDDING_DEPLOYMENT_NAME` | Your Cohere Embed deployment |
| `FOUNDRY_AI_SERVICES_ENDPOINT` | `https://<resource>.cognitiveservices.azure.com/` |
| `LEVEL3_BLOCKLIST_NAME` | `contoso-level3-terms` |

The function's identity needs **Foundry User** on the Foundry resource.

## Run locally

1. In `EndpointEvaluators`, copy `local.settings.json.template` to `local.settings.json` and fill it in.
2. Sign in with `az login`.
3. Press F5 and send the requests in `EndpointEvaluators/answer-drift.http` and `EndpointEvaluators/pii-conversation.http`.
