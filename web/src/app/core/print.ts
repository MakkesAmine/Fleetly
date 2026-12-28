/** Opens the print window of the browser for a PDF of this site, without leaving the page. */
export function printPdf(address: string): void {
  document.getElementById('fl-print')?.remove();
  const frame = document.createElement('iframe');
  frame.id = 'fl-print';
  frame.src = address;
  frame.title = 'PDF';
  frame.style.cssText = 'position:fixed;right:0;bottom:0;width:1px;height:1px;border:0;opacity:0';
  frame.addEventListener('load', () => {
    try {
      frame.contentWindow!.focus();
      frame.contentWindow!.print();
    } catch {
      window.open(address, '_blank', 'noopener');
    }
  });
  document.body.append(frame);
}
