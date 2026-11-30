// Default path delegates to the unchanged upstream processing service.
using System;
using System.Drawing;
using Microsoft.Extensions.DependencyInjection;
using Translumo.Configuration;
using Translumo.Processing;
namespace Translumo.GameLingo;
public sealed class ProcessingRouter : IProcessingService
{
    private readonly IServiceProvider services;
    private readonly ZoneSettings options;
    private IProcessingService active;
    public ProcessingRouter(IServiceProvider services,ZoneSettings options){this.services=services;this.options=options;}
    public bool IsStarted=>active?.IsStarted==true;
    public void StartProcessing(){
        if(IsStarted)return;
        if(!System.Windows.Application.Current.Dispatcher.CheckAccess()){System.Windows.Application.Current.Dispatcher.Invoke(StartProcessing);return;}
        options.PrepareStart();
        active=options.SessionOptions().Mode==0?services.GetRequiredService<TranslationProcessingService>():services.GetRequiredService<ZoneProcessingService>();
        active.StartProcessing();
    }
    public void ProcessOnce(RectangleF area){
        if(IsStarted)return;
        services.GetRequiredService<TranslationProcessingService>().ProcessOnce(area);
    }
    public void StopProcessing(){if(IsStarted)active.StopProcessing();}
}
