using System.Text.Json;
using System.Threading.Tasks;

namespace Wraeclast.App.Web;

internal delegate Task<object?> RpcHandler(JsonElement args, Bridge caller);
