// Visibilidade de internals para o projeto de testes único (D3 do
// docs/BacklogTUI.md): Host.Tests exercita helpers internal das views
// (TryHandle* de mouse/clique) sem driver de terminal.
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Host.Tests")]