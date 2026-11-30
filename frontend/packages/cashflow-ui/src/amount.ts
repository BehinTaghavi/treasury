/** An amount as the amount boxes hold it: plain digits, without a float's tail ("12500000", "100.5"). */
export const amountText = (n: number | null | undefined) => (n === null || n === undefined ? '' : String(Number(n.toFixed(4))))
