export async function sendPayment(payment, shouldThrow) {
    const url = new URL("api/payments", document.baseURI);
    url.searchParams.set("throw", String(shouldThrow));

    const response = await fetch(url, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payment)
    });
    const body = await response.json();
    if (response.ok && typeof body.receipt !== "string") {
        throw new Error("The fake payment API returned a success response without a receipt.");
    }

    return {
        statusCode: response.status,
        receipt: body.receipt ?? null,
        detail: body.detail ?? body.title ?? response.statusText
    };
}
