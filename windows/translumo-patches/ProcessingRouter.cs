// Default path delegates to the original upstream processing service.
using System;
using System.Drawing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Translumo.Processing;
using Translumo.Processing.Interfaces;
namespace Translumo.GameLingo;
public sealed class ProcessingRouter : IProcessingService
{
    private readonly IServiceProvider services;
    private readonly ZoneSettings options;
    private readonly IChatTextMediator mediator;
    private readonly ILogger<ProcessingRouter> logger;
    private IProcessingService active;
    public ProcessingRouter(IServiceProvider services,ZoneSettings options,IChatTextMediator mediator,ILogger<ProcessingRouter> logger)
    {this.services=services;this.options=options;this.mediator=mediator;this.logger=logger;}
    public bool IsStarted=>active?.IsStarted==true;
    private void Report(Exception ex)
    {
        logger.LogError(ex,"Unable to initialize translation service");
        mediator.SendText(UiText.T("Translation could not start: ","Překlad se nepodařilo spustit: ")+ex.GetBaseException().Message,false);
    }
    private bool checking;
    public async void StartProcessing(){
        if(!System.Windows.Application.Current.Dispatcher.CheckAccess()){System.Windows.Application.Current.Dispatcher.Invoke(StartProcessing);return;}
        if(IsStarted||checking||OcrLanguageInstaller.Busy)return;
        checking=true;
        try{
            options.PrepareStart();
            if(!await OcrLanguageInstaller.CheckOrOfferAsync(options.SessionSource()))return;
            active=options.SessionOptions().Mode==0?services.GetRequiredService<TranslationProcessingService>():services.GetRequiredService<ZoneProcessingService>();
            active.StartProcessing();
        }catch(Exception ex){Report(ex);}
        finally{checking=false;}
    }
    public async void ProcessOnce(RectangleF area){
        if(!System.Windows.Application.Current.Dispatcher.CheckAccess()){System.Windows.Application.Current.Dispatcher.Invoke(()=>ProcessOnce(area));return;}
        if(IsStarted||checking||OcrLanguageInstaller.Busy)return;
        checking=true;
        try{
            if(!await OcrLanguageInstaller.CheckOrOfferAsync(options.Describe(options.SourceLanguage)))return;
            services.GetRequiredService<TranslationProcessingService>().ProcessOnce(area);
        }
        catch(Exception ex){Report(ex);}
        finally{checking=false;}
    }
    public void StopProcessing(){
        if(!System.Windows.Application.Current.Dispatcher.CheckAccess()){System.Windows.Application.Current.Dispatcher.Invoke(StopProcessing);return;}
        if(IsStarted)try{active.StopProcessing();}catch(Exception ex){Report(ex);}
    }
}
